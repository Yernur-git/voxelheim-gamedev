using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Voxelheim.Core;
using Voxelheim.Enemies.Abilities;
using Voxelheim.Enemies.AI;
using Voxelheim.Progression.EditorTools;
using Object = UnityEngine.Object;

namespace Voxelheim.Enemies.EditorTools
{
    /// <summary>
    /// Stage 4 enemy content (STORY_AND_CONTENT.md), batch:
    /// <c>-executeMethod Voxelheim.Enemies.EditorTools.EnemyContentBuilder.BuildAll</c>.
    /// Creates or updates, keeping GUIDs:
    /// <list type="bullet">
    /// <item><c>Data/enemy_goblin_shaman.asset</c>, <c>enemy_goblin_warchief.asset</c>, <c>enemy_ruins_guardian.asset</c>.</item>
    /// <item>Prefab variants <c>Prefabs/enemy_goblin_shaman.prefab</c> and <c>enemy_goblin_warchief.prefab</c> (of the
    /// Art Direction goblin <c>enemy_goblin_raider_AD.prefab</c>) and <c>enemy_ruins_guardian.prefab</c> (of
    /// <c>enemy_skeleton_guard.prefab</c>); the source prefabs are not modified. Same animator controllers and clips.</item>
    /// <item><c>Prefabs/fx_goblin_shaman_bolt.prefab</c> and the tinted / unlit materials in <c>Materials/</c>.</item>
    /// </list>
    /// Throws on failure (batch exit code ≠ 0). Every line is also logged as "ENEMY_CONTENT ...".
    /// </summary>
    public static class EnemyContentBuilder
    {
        private const string Root = "Assets/_Project/Enemies";
        private const string DataFolder = Root + "/Data";
        private const string PrefabsFolder = Root + "/Prefabs";
        private const string MaterialsFolder = Root + "/Materials";
        private const string GuardianMaterialsFolder = MaterialsFolder + "/Guardian";

        public const string GoblinAdPrefabPath = "Assets/_Project/ArtDirection/Prefabs/enemy_goblin_raider_AD.prefab";
        public const string SkeletonPrefabPath = Root + "/Prefabs/enemy_skeleton_guard.prefab";
        public const string VoxelMaterialPath = "Assets/_Project/ArtDirection/Materials/M_AD_Voxel.mat";

        public const string ShamanId = "enemy.goblin_shaman";
        public const string WarchiefId = "enemy.goblin_warchief";
        public const string GuardianId = "enemy.ruins_guardian";
        public const string SkeletonId = "enemy.skeleton_guard";

        public const string ShamanDefinitionPath = DataFolder + "/enemy_goblin_shaman.asset";
        public const string WarchiefDefinitionPath = DataFolder + "/enemy_goblin_warchief.asset";
        public const string GuardianDefinitionPath = DataFolder + "/enemy_ruins_guardian.asset";
        public const string ShamanPrefabPath = PrefabsFolder + "/enemy_goblin_shaman.prefab";
        public const string WarchiefPrefabPath = PrefabsFolder + "/enemy_goblin_warchief.prefab";
        public const string GuardianPrefabPath = PrefabsFolder + "/enemy_ruins_guardian.prefab";
        public const string BoltPrefabPath = PrefabsFolder + "/fx_goblin_shaman_bolt.prefab";

        /// <summary>The three definitions this builder makes (for the game scene's EncounterManager).</summary>
        public static readonly string[] DefinitionPaths = { ShamanDefinitionPath, WarchiefDefinitionPath, GuardianDefinitionPath };

        private static readonly StringBuilder Log = new StringBuilder();

        private static void Report(string line)
        {
            Debug.Log("ENEMY_CONTENT " + line);
            Log.AppendLine(line);
        }

        [MenuItem("Voxelheim/Enemies & Progression/Build Stage 4 Enemies (shaman, warchief, guardian)")]
        public static void BuildAll()
        {
            Log.Clear();
            ProgressionDataBuilder.EnsureFolder(DataFolder);
            ProgressionDataBuilder.EnsureFolder(PrefabsFolder);
            ProgressionDataBuilder.EnsureFolder(MaterialsFolder);
            ProgressionDataBuilder.EnsureFolder(GuardianMaterialsFolder);

            var goblinBase = LoadRequired<GameObject>(GoblinAdPrefabPath);
            var skeletonBase = LoadRequired<GameObject>(SkeletonPrefabPath);
            var voxel = AssetDatabase.LoadAssetAtPath<Material>(VoxelMaterialPath);

            var boltMaterial = UnlitMaterial("M_Enemies_ShamanBolt", new Color(0.86f, 0.42f, 1f));
            var ringMaterial = UnlitMaterial("M_Enemies_TelegraphRing", new Color(1f, 0.38f, 0.12f));
            var fillMaterial = UnlitMaterial("M_Enemies_TelegraphFill", new Color(0.62f, 0.1f, 0.06f));
            var bolt = BuildBolt(boltMaterial);

            // Definitions first (the prefabs reference them), prefabs second, then the definitions' prefab field.
            var shaman = Definition(ShamanDefinitionPath, ShamanId);
            var warchief = Definition(WarchiefDefinitionPath, WarchiefId);
            var guardian = Definition(GuardianDefinitionPath, GuardianId);

            var shamanPrefab = BuildShaman(goblinBase, voxel, shaman, bolt, boltMaterial);
            var warchiefPrefab = BuildWarchief(goblinBase, voxel, warchief, ringMaterial, fillMaterial);
            var guardianPrefab = BuildGuardian(skeletonBase, guardian, ringMaterial, fillMaterial);

            // Ranged magic: keeps 6-8 m, slow bolt (base 6 + magic power 8).
            Setup(shaman, "Goblin Shaman", new CharacterStats(35f, 0f, 2f, 8f, 1f, 2f), xp: 35, level: 2,
                patrol: 1.4f, chase: 3.4f, radius: 4f, wait: 2.5f, detect: 11f, lose: 16f, leash: 20f,
                range: 8f, baseDamage: 6f, type: DamageType.Magic, cooldown: 2.4f, hitDelay: 0.38f, prefab: shamanPrefab, despawn: 2.5f);
            // Mini-boss of floor 2: heavy cleave, enrages below 50 % and leap-slams.
            Setup(warchief, "Goblin Warchief", new CharacterStats(260f, 0f, 11f, 0f, 1f, 10f), xp: 150, level: 5,
                patrol: 1.3f, chase: 3.6f, radius: 1.5f, wait: 3f, detect: 7f, lose: 18f, leash: 18f,
                range: 2.1f, baseDamage: 10f, type: DamageType.Physical, cooldown: 1.6f, hitDelay: 0.38f, prefab: warchiefPrefab, despawn: 3f);
            // Final boss of floor 3: heavy melee, ground slam and skeleton adds from 66 %, faster from 33 %.
            Setup(guardian, "Ruins Guardian", new CharacterStats(520f, 0f, 12f, 0f, 1f, 18f), xp: 400, level: 8,
                patrol: 1f, chase: 2.3f, radius: 1.5f, wait: 3f, detect: 8f, lose: 20f, leash: 20f,
                range: 3f, baseDamage: 14f, type: DamageType.Physical, cooldown: 2.4f, hitDelay: 0.54f, prefab: guardianPrefab, despawn: 3.5f);

            AssetDatabase.SaveAssets();
            Verify();
            Report("BUILD_DONE");
        }

        // ------------------------------------------------------------------ definitions

        private static EnemyDefinition Definition(string path, string id)
        {
            var definition = ProgressionDataBuilder.LoadOrCreate<EnemyDefinition>(path);
            ProgressionDataBuilder.SetDefinitionId(definition, id);
            EditorUtility.SetDirty(definition);
            return definition;
        }

        private static void Setup(EnemyDefinition definition, string defaultName, CharacterStats stats, int xp, int level,
            float patrol, float chase, float radius, float wait, float detect, float lose, float leash,
            float range, float baseDamage, DamageType type, float cooldown, float hitDelay, GameObject prefab, float despawn)
        {
            var id = definition.Id;
            definition.EditorSetup(id + ".name", id + ".desc", defaultName, stats, xp, patrol, chase, radius, wait,
                detect, lose, leash, range, baseDamage, type, cooldown, hitDelay, prefab, despawn);
            var so = new SerializedObject(definition);
            so.FindProperty("level").intValue = level;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(definition);
            Report($"DEFINITION {AssetDatabase.GetAssetPath(definition)} id={id} level={definition.Level} stats=[{definition.Stats}] " +
                   $"xp={definition.XpReward} range={definition.AttackRange} damage={definition.AttackBaseDamage} {definition.AttackDamageType} " +
                   $"cooldown={definition.AttackCooldown} prefab={AssetDatabase.GetAssetPath(prefab)}");
        }

        // ------------------------------------------------------------------ shaman

        private static GameObject BuildShaman(GameObject goblinBase, Material voxel, EnemyDefinition definition, MagicBolt bolt, Material orbMaterial)
        {
            return SaveVariant(goblinBase, ShamanPrefabPath, root =>
            {
                root.transform.localScale = Vector3.one * 0.95f;
                RecordInstance(root.transform);
                var controller = WireController(root, definition, spread: false);
                var model = ModelOf(controller);

                var robe = TintedCopy(voxel ?? FirstMaterial(model), $"{MaterialsFolder}/M_Enemies_ShamanRobe.mat", new Color(0.7f, 0.45f, 1.15f));
                var skin = TintedCopy(voxel ?? FirstMaterial(model), $"{MaterialsFolder}/M_Enemies_ShamanSkin.mat", new Color(0.82f, 0.95f, 1.05f));
                var tinted = TintGoblin(model, robe, skin);

                // Glowing orb in the right hand: the bolt's cast point (a "staff" reading on the AD goblin's club).
                var hand = FindDeep(model, "hand_R");
                var orb = Sphere("StaffOrb", hand != null ? hand : root.transform, orbMaterial, 0.22f);
                orb.transform.position = hand != null ? hand.position + Vector3.up * 0.12f : root.transform.TransformPoint(new Vector3(0f, 1.1f, 0.45f));

                var caster = root.AddComponent<RangedCasterAbility>();
                caster.Configure(bolt, orb.transform);
                Report($"SHAMAN tintedRenderers={tinted} castPoint={(hand != null ? "hand_R" : "chest (hand_R not found)")} scale=0.95");
            });
        }

        private static MagicBolt BuildBolt(Material material)
        {
            var root = new GameObject("fx_goblin_shaman_bolt");
            try
            {
                var bolt = root.AddComponent<MagicBolt>();
                var visual = new GameObject("Visual").transform;
                visual.SetParent(root.transform, false);
                Sphere("Orb", visual, material, 0.34f);
                Sphere("Spark_A", visual, material, 0.12f).transform.localPosition = new Vector3(0.26f, 0f, 0f);
                Sphere("Spark_B", visual, material, 0.12f).transform.localPosition = new Vector3(-0.26f, 0f, 0f);
                var so = new SerializedObject(bolt);
                so.FindProperty("visual").objectReferenceValue = visual;
                so.FindProperty("radius").floatValue = 0.22f;
                so.ApplyModifiedPropertiesWithoutUndo();
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, BoltPrefabPath, out var ok);
                if (!ok || prefab == null) throw new InvalidOperationException("Could not save " + BoltPrefabPath);
                Report($"PREFAB {BoltPrefabPath} renderers={prefab.GetComponentsInChildren<Renderer>(true).Length} colliders={prefab.GetComponentsInChildren<Collider>(true).Length}");
                return prefab.GetComponent<MagicBolt>();
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        // ------------------------------------------------------------------ warchief

        private static GameObject BuildWarchief(GameObject goblinBase, Material voxel, EnemyDefinition definition, Material ring, Material fill)
        {
            return SaveVariant(goblinBase, WarchiefPrefabPath, root =>
            {
                root.transform.localScale = Vector3.one * 1.5f;
                RecordInstance(root.transform);
                var controller = WireController(root, definition, spread: false);
                var model = ModelOf(controller);
                var source = voxel ?? FirstMaterial(model);

                var body = TintedCopy(source, $"{MaterialsFolder}/M_Enemies_WarchiefBody.mat", new Color(1f, 0.5f, 0.42f));
                var skin = TintedCopy(source, $"{MaterialsFolder}/M_Enemies_WarchiefSkin.mat", new Color(0.78f, 0.88f, 0.7f));
                var bodyRage = TintedCopy(source, $"{MaterialsFolder}/M_Enemies_WarchiefBodyEnraged.mat", new Color(1.35f, 0.32f, 0.24f));
                var skinRage = TintedCopy(source, $"{MaterialsFolder}/M_Enemies_WarchiefSkinEnraged.mat", new Color(1.2f, 0.62f, 0.5f));
                TintGoblin(model, body, skin);
                var enrage = model.GetComponentsInChildren<Renderer>(true).Select(r =>
                {
                    var isBody = IsGoblinBody(r, model);
                    return new BossAbility.EnrageMaterials
                    {
                        renderer = r,
                        normal = Fill(r.sharedMaterials.Length, isBody ? body : skin),
                        enraged = Fill(r.sharedMaterials.Length, isBody ? bodyRage : skinRage),
                    };
                }).ToArray();

                var telegraph = Telegraph(root, ring, fill);
                var boss = root.AddComponent<BossAbility>();
                boss.Configure(false, new[]
                {
                    // Below 50 %: enraged (faster, harder hits) and leap slams.
                    new BossPhase(0.5f, summonCount: 0, slamEnabled: true, enraged: true,
                        attackSpeedMultiplier: 1.35f, moveSpeedMultiplier: 1.3f, damageMultiplier: 1.15f),
                }, telegraph, leapSlam: true, addTypeId: null);
                SetBossTuning(boss, enrage, telegraphSeconds: 0.8f, recover: 0.7f, cooldown: 7f, trigger: 9f, reach: 8f,
                    radius: 2.6f, damage: 10f, maxAdds: 0);
                Report($"WARCHIEF scale=1.5 enrageRenderers={enrage.Length} leap=true radius=2.6");
            });
        }

        // ------------------------------------------------------------------ guardian

        private static GameObject BuildGuardian(GameObject skeletonBase, EnemyDefinition definition, Material ring, Material fill)
        {
            return SaveVariant(skeletonBase, GuardianPrefabPath, root =>
            {
                root.transform.localScale = Vector3.one * 2f;
                RecordInstance(root.transform);
                var controller = WireController(root, definition, spread: false);
                var model = ModelOf(controller);

                var normal = new Dictionary<Material, Material>();
                var enraged = new Dictionary<Material, Material>();
                var renderers = model.GetComponentsInChildren<Renderer>(true);
                var entries = new List<BossAbility.EnrageMaterials>();
                foreach (var r in renderers)
                {
                    var source = r.sharedMaterials;
                    var n = new Material[source.Length];
                    var e = new Material[source.Length];
                    for (var i = 0; i < source.Length; i++)
                    {
                        var m = source[i];
                        if (m == null) continue;
                        if (!normal.TryGetValue(m, out n[i]))
                        {
                            var file = SafeName(m.name);
                            var glow = m.name.IndexOf("magic", StringComparison.OrdinalIgnoreCase) >= 0;
                            n[i] = normal[m] = TintedCopy(m, $"{GuardianMaterialsFolder}/M_Guardian_{file}.mat", GuardianTint(m.name),
                                glow ? new Color(0.2f, 1.7f, 1.4f) : (Color?)null);
                            enraged[m] = TintedCopy(m, $"{GuardianMaterialsFolder}/M_Guardian_{file}_Enraged.mat",
                                GuardianTint(m.name) * new Color(1.25f, 0.75f, 0.7f, 1f),
                                glow ? new Color(2.2f, 0.25f, 0.12f) : (Color?)null);
                        }

                        e[i] = enraged[m];
                    }

                    r.sharedMaterials = n;
                    RecordInstance(r);
                    entries.Add(new BossAbility.EnrageMaterials { renderer = r, normal = n, enraged = e });
                }

                var telegraph = Telegraph(root, ring, fill);
                var boss = root.AddComponent<BossAbility>();
                boss.Configure(true, new[]
                {
                    // ≤ 66 %: ground slam + 1 skeleton guard. ≤ 33 %: 1 more, attacks faster, red eyes.
                    // (Lead balance pass, stage 4: 2 + 2 adds overwhelmed a level-5 hero in the full playthrough.)
                    new BossPhase(0.66f, summonCount: 1, slamEnabled: true),
                    new BossPhase(0.33f, summonCount: 1, slamEnabled: true, enraged: true,
                        attackSpeedMultiplier: 1.4f, moveSpeedMultiplier: 1.15f, damageMultiplier: 1.15f),
                }, telegraph, leapSlam: false, addTypeId: SkeletonId);
                SetBossTuning(boss, entries.ToArray(), telegraphSeconds: 0.8f, recover: 0.8f, cooldown: 8f, trigger: 7f, reach: 3.5f,
                    radius: 3.2f, damage: 12f, maxAdds: 2);
                Report($"GUARDIAN scale=2 materials={normal.Count} ({string.Join(",", normal.Keys.Select(k => k.name))}) adds={SkeletonId}");
            });
        }

        private static Color GuardianTint(string materialName)
        {
            var n = materialName.ToLowerInvariant();
            if (n.Contains("magic")) return new Color(0.45f, 1f, 0.9f);
            if (n.Contains("bone") || n.Contains("white")) return new Color(0.5f, 0.48f, 0.46f); // dark, old bone
            if (n.Contains("iron")) return new Color(0.5f, 0.56f, 0.68f);
            if (n.Contains("cloth")) return new Color(0.45f, 0.3f, 0.55f);
            if (n.Contains("gold")) return new Color(0.85f, 0.7f, 0.45f);
            return new Color(0.6f, 0.6f, 0.62f);
        }

        // ------------------------------------------------------------------ shared pieces

        private static GameObject SaveVariant(GameObject basePrefab, string path, Action<GameObject> configure)
        {
            var root = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab);
            try
            {
                root.name = System.IO.Path.GetFileNameWithoutExtension(path);
                configure(root);
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, path, out var ok);
                if (!ok || prefab == null) throw new InvalidOperationException("Could not save " + path);
                Report($"PREFAB {path} variantOf={AssetDatabase.GetAssetPath(basePrefab)} " +
                       $"isVariant={PrefabUtility.GetPrefabAssetType(prefab) == PrefabAssetType.Variant} " +
                       $"components={string.Join(",", prefab.GetComponents<Component>().Select(c => c.GetType().Name))}");
                return prefab;
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static EnemyController WireController(GameObject root, EnemyDefinition definition, bool spread)
        {
            var controller = root.GetComponent<EnemyController>() ?? throw new InvalidOperationException(root.name + " has no EnemyController");
            var so = new SerializedObject(controller);
            so.FindProperty("definition").objectReferenceValue = definition;
            so.FindProperty("spreadAroundTarget").boolValue = spread;
            so.ApplyModifiedPropertiesWithoutUndo();
            if (controller.Animator == null) throw new InvalidOperationException(root.name + ": EnemyController.animator is not set");
            return controller;
        }

        private static Transform ModelOf(EnemyController controller) => controller.Animator.transform;

        private static GroundTelegraph Telegraph(GameObject root, Material ring, Material fill)
        {
            var go = new GameObject("SlamTelegraph");
            go.transform.SetParent(root.transform, false);
            var telegraph = go.AddComponent<GroundTelegraph>();
            telegraph.Configure(ring, fill);
            return telegraph;
        }

        private static void SetBossTuning(BossAbility boss, BossAbility.EnrageMaterials[] enrage, float telegraphSeconds, float recover,
            float cooldown, float trigger, float reach, float radius, float damage, int maxAdds)
        {
            var so = new SerializedObject(boss);
            so.FindProperty("telegraphSeconds").floatValue = telegraphSeconds;
            so.FindProperty("recoverSeconds").floatValue = recover;
            so.FindProperty("slamCooldown").floatValue = cooldown;
            so.FindProperty("slamTriggerDistance").floatValue = trigger;
            so.FindProperty("slamReach").floatValue = reach;
            so.FindProperty("slamRadius").floatValue = radius;
            so.FindProperty("slamBaseDamage").floatValue = damage;
            so.FindProperty("maxAddsAlive").intValue = maxAdds;
            var list = so.FindProperty("enrageMaterials");
            list.arraySize = enrage.Length;
            for (var i = 0; i < enrage.Length; i++)
            {
                var element = list.GetArrayElementAtIndex(i);
                element.FindPropertyRelative("renderer").objectReferenceValue = enrage[i].renderer;
                SetMaterials(element.FindPropertyRelative("normal"), enrage[i].normal);
                SetMaterials(element.FindPropertyRelative("enraged"), enrage[i].enraged);
            }

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetMaterials(SerializedProperty array, Material[] materials)
        {
            array.arraySize = materials.Length;
            for (var i = 0; i < materials.Length; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = materials[i];
        }

        /// <summary>AD goblin parts are "AD_Goblin_&lt;bone&gt;": the body part carries the clothes.</summary>
        private static int TintGoblin(Transform model, Material body, Material skin)
        {
            var renderers = model.GetComponentsInChildren<Renderer>(true);
            foreach (var r in renderers)
            {
                r.sharedMaterials = Fill(r.sharedMaterials.Length, IsGoblinBody(r, model) ? body : skin);
                RecordInstance(r);
            }

            return renderers.Length;
        }

        private static bool IsGoblinBody(Renderer renderer, Transform model)
        {
            var anyBody = model.GetComponentsInChildren<Renderer>(true).Any(r => r.name.IndexOf("body", StringComparison.OrdinalIgnoreCase) >= 0);
            return !anyBody || renderer.name.IndexOf("body", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static Material[] Fill(int count, Material material)
        {
            var result = new Material[Mathf.Max(1, count)];
            for (var i = 0; i < result.Length; i++) result[i] = material;
            return result;
        }

        private static Material FirstMaterial(Transform model)
        {
            var r = model.GetComponentsInChildren<Renderer>(true).FirstOrDefault(x => x.sharedMaterial != null);
            return r != null ? r.sharedMaterial : throw new InvalidOperationException(model.name + " has no material to tint");
        }

        private static Transform FindDeep(Transform parent, string exactName)
        {
            foreach (var t in parent.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == exactName) return t;
            }

            return null;
        }

        /// <summary>Colliderless sphere with the given world diameter under <paramref name="parent"/>.</summary>
        private static GameObject Sphere(string name, Transform parent, Material material, float worldDiameter)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = name;
            go.transform.SetParent(parent, false);
            var parentScale = parent.lossyScale;
            var s = Mathf.Max(1e-4f, Mathf.Abs((parentScale.x + parentScale.y + parentScale.z) / 3f));
            go.transform.localScale = Vector3.one * (worldDiameter / s);
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return go;
        }

        private static Material UnlitMaterial(string name, Color color)
        {
            var path = $"{MaterialsFolder}/{name}.mat";
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color")
                         ?? throw new InvalidOperationException("No unlit shader found");
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }
            else if (material.shader != shader)
            {
                material.shader = shader;
            }

            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            Report($"MATERIAL {path} shader={material.shader.name} color=#{ColorUtility.ToHtmlStringRGB(color)}");
            return material;
        }

        /// <summary>
        /// Copy of <paramref name="source"/> (same shader and properties) with its colour multiplied by
        /// <paramref name="tint"/> (_Tint for the AD voxel shader, otherwise _BaseColor/_Color) and an optional emission.
        /// Re-running updates the existing asset (same GUID).
        /// </summary>
        private static Material TintedCopy(Material source, string path, Color tint, Color? emission = null)
        {
            if (source == null) throw new InvalidOperationException("No source material for " + path);
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(source);
                AssetDatabase.CreateAsset(material, path);
            }
            else
            {
                material.shader = source.shader;
                material.CopyPropertiesFromMaterial(source);
            }

            material.name = System.IO.Path.GetFileNameWithoutExtension(path);
            if (material.HasProperty("_Tint")) material.SetColor("_Tint", Multiply(source.GetColor("_Tint"), tint));
            else
            {
                if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Multiply(source.GetColor("_BaseColor"), tint));
                if (material.HasProperty("_Color")) material.SetColor("_Color", Multiply(source.GetColor("_Color"), tint));
            }

            if (material.HasProperty("_EmissionColor"))
            {
                if (emission.HasValue)
                {
                    material.EnableKeyword("_EMISSION");
                    material.SetColor("_EmissionColor", emission.Value);
                    material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                }
                else
                {
                    material.DisableKeyword("_EMISSION");
                    material.SetColor("_EmissionColor", Color.black);
                }
            }

            material.enableInstancing = source.enableInstancing;
            EditorUtility.SetDirty(material);
            Report($"MATERIAL {path} from={source.name} shader={material.shader.name} tint={tint} emission={(emission.HasValue ? emission.Value.ToString() : "-")}");
            return material;
        }

        private static Color Multiply(Color a, Color b) => new Color(a.r * b.r, a.g * b.g, a.b * b.b, a.a);

        private static string SafeName(string name)
        {
            var sb = new StringBuilder(name.Length);
            foreach (var c in name) sb.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_');
            return sb.ToString();
        }

        private static void RecordInstance(Object component)
        {
            if (PrefabUtility.IsPartOfPrefabInstance(component)) PrefabUtility.RecordPrefabInstancePropertyModifications(component);
        }

        private static T LoadRequired<T>(string path) where T : Object
        {
            return AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new InvalidOperationException("Missing asset " + path);
        }

        // ------------------------------------------------------------------ checks

        private static void Verify()
        {
            foreach (var (path, id) in new[] { (ShamanDefinitionPath, ShamanId), (WarchiefDefinitionPath, WarchiefId), (GuardianDefinitionPath, GuardianId) })
            {
                var definition = LoadRequired<EnemyDefinition>(path);
                if (definition.Id != id || !definition.HasValidId) throw new InvalidOperationException($"{path}: id '{definition.Id}' != {id}");
                var prefab = definition.Prefab;
                if (prefab == null) throw new InvalidOperationException(path + ": no prefab");
                var controller = prefab.GetComponent<EnemyController>();
                if (controller == null || controller.Definition != definition) throw new InvalidOperationException(path + ": prefab controller is not wired to the definition");
                var boss = prefab.GetComponent<IBossTarget>() != null;
                if (boss != (id != ShamanId)) throw new InvalidOperationException($"{id}: IBossTarget expected={id != ShamanId}, found={boss}");
                Report($"VERIFY {id} prefab={AssetDatabase.GetAssetPath(prefab)} boss={boss} ability={prefab.GetComponent<EnemyAbility>()?.GetType().Name}");
            }
        }
    }
}

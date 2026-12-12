using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Voxelheim.World.MenuCamp;
using Object = UnityEngine.Object;

namespace Voxelheim.MenuCamp.EditorTools
{
    /// <summary>
    /// Builds the main menu camp from code (regenerable): materials, the hero menu animator controller
    /// (AC_HeroMenu), the post profile and Assets/_Project/Scenes/MenuCamp.unity (added to Build Settings).
    /// Sources: World/MenuCamp/Models/world_menucamp.fbx (Tools/Blender/world_menucamp.py), the game's hero rig
    /// and race meshes (ArtDirection/Models/Rigged), the menu clips (ArtDirection/Animation/Menu,
    /// Tools/Blender/artdir_hero_menu_anim.py) and the reward weapon models.
    /// Batch: <c>-executeMethod Voxelheim.MenuCamp.EditorTools.MenuCampBuilder.BuildAllBatch</c>.
    /// </summary>
    public static class MenuCampBuilder
    {
        public const string Root = "Assets/_Project/World/MenuCamp/";
        public const string MaterialsFolder = Root + "Materials/";
        public const string SettingsFolder = Root + "Settings/";
        public const string EnvironmentModel = Root + "Models/world_menucamp.fbx";
        public const string MenuAnimModel = "Assets/_Project/ArtDirection/Animation/Menu/AD_HeroMenuAnim.fbx";
        public const string ControllerPath = "Assets/_Project/ArtDirection/Animation/Menu/AC_HeroMenu.controller";
        public const string HeroModel = "Assets/_Project/ArtDirection/Models/Rigged/AD_HeroAnim.fbx";
        public const string PostProfilePath = SettingsFolder + "MC_PostProfile.asset";

        public static readonly (string race, string fbx, float scale, string greeting)[] Races =
        {
            (MenuCampLayout.HumanId, null, 1f, MenuHeroActor.StandGreetA),
            (MenuCampLayout.ElfId, "Assets/_Project/ArtDirection/Models/Rigged/AD_HeroRace_Elf.fbx", 1.03f, MenuHeroActor.StandGreetB),
            (MenuCampLayout.OrcId, "Assets/_Project/ArtDirection/Models/Rigged/AD_HeroRace_Orc.fbx", 1.06f, MenuHeroActor.StandGreetC),
        };

        /// <summary>Tip of the crook pole the hanging lantern hangs from (world_menucamp.py HOOK).</summary>
        public static readonly Vector3 HangingLanternHook = new Vector3(-2.16f, 1.56f, 0.3f);

        /// <summary>Lantern glass centres (camp-local) for the halo sprites: ground lantern, crate lantern.</summary>
        public static readonly Vector3[] LanternGlows = { new Vector3(2.15f, 0.17f, -0.15f), new Vector3(3.75f, 1.07f, 2.35f) };

        private static readonly List<string> Log = new List<string>();

        [MenuItem("Voxelheim/Menu Camp/Build Menu Camp (MenuCamp.unity)")]
        public static void BuildAll()
        {
            Log.Clear();
            ImportSources();
            var mats = EnsureMaterials();
            var controller = EnsureController();
            var profile = EnsurePostProfile();
            BuildScene(mats, controller, profile);
            EnsureBuildSettings();
            AssetDatabase.SaveAssets();
            foreach (var line in Log) Debug.Log("MENUCAMP " + line);
            Debug.Log("MENUCAMP_BUILD_DONE");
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
                Debug.LogError("MENUCAMP_BUILD_FAILED " + e);
                EditorApplication.Exit(1);
            }
        }

        // ------------------------------------------------------------------ sources

        private static void ImportSources()
        {
            foreach (var path in new[] { EnvironmentModel, MenuAnimModel })
            {
                if (AssetImporter.GetAtPath(path) == null) throw new InvalidOperationException("Missing " + path + " (run the Blender scripts)");
            }

            var clips = LoadClips();
            if (clips.Count == 0 || clips.Keys.Any(k => k.Contains("|")))
            {
                AssetDatabase.ImportAsset(MenuAnimModel, ImportAssetOptions.ForceUpdate);
                clips = LoadClips();
            }

            var missing = MenuHeroActor.AllStates.Where(s => !clips.ContainsKey(s)).ToArray();
            if (missing.Length > 0) throw new InvalidOperationException($"{MenuAnimModel} lacks clips: {string.Join(", ", missing)}");
            Log.Add("clips: " + string.Join(", ", clips.Select(c => $"{c.Key} {c.Value.length:F2}s{(c.Value.isLooping ? " loop" : "")}")));
        }

        private static Dictionary<string, AnimationClip> LoadClips() =>
            AssetDatabase.LoadAllAssetsAtPath(MenuAnimModel).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__", StringComparison.Ordinal))
                .GroupBy(c => c.name).ToDictionary(g => g.Key, g => g.First());

        // ------------------------------------------------------------------ materials

        public sealed class Mats
        {
            public Material Voxel, Backdrop, Sky, FireSoft, FireSquare, Smoke;
        }

        private static Material EnsureMaterial(string name, string shaderName, Action<Material> setup)
        {
            var path = MaterialsFolder + name + ".mat";
            var shader = Shader.Find(shaderName) ?? throw new InvalidOperationException("Shader not found: " + shaderName);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }

            mat.shader = shader;
            setup?.Invoke(mat);
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Mats EnsureMaterials()
        {
            EnsureFolder(MaterialsFolder);
            var m = new Mats
            {
                Voxel = EnsureMaterial("MC_CampVoxel", "Voxelheim/MenuCamp/CampVoxel", mat => mat.SetFloat("_SunWrap", 0.15f)),
                Backdrop = EnsureMaterial("MC_Backdrop", "Voxelheim/MenuCamp/CampVoxel", mat =>
                {
                    mat.SetFloat("_SunWrap", 0.3f);
                    mat.SetFloat("_FireScale", 0f);
                }),
                Sky = EnsureMaterial("MC_Sky", "Voxelheim/MenuCamp/Sky", null),
                FireSoft = EnsureMaterial("MC_FireSoft", "Voxelheim/MenuCamp/FireParticle", mat =>
                {
                    mat.SetFloat("_Soft", 1f);
                    mat.SetFloat("_Intensity", 2f);
                    mat.SetFloat("_SrcBlend", (float)BlendMode.One);
                    mat.SetFloat("_DstBlend", (float)BlendMode.One);
                }),
                FireSquare = EnsureMaterial("MC_FireSquare", "Voxelheim/MenuCamp/FireParticle", mat =>
                {
                    mat.SetFloat("_Soft", 0f);
                    mat.SetFloat("_Intensity", 2.4f);
                    mat.SetFloat("_SrcBlend", (float)BlendMode.One);
                    mat.SetFloat("_DstBlend", (float)BlendMode.One);
                }),
                Smoke = EnsureMaterial("MC_Smoke", "Voxelheim/MenuCamp/FireParticle", mat =>
                {
                    mat.SetFloat("_Soft", 1f);
                    mat.SetFloat("_Intensity", 1f);
                    mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                    mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                }),
            };
            m.Sky.renderQueue = (int)RenderQueue.Background;
            return m;
        }

        // ------------------------------------------------------------------ animator controller

        /// <summary>AC_HeroMenu: one state per menu clip (MenuHeroActor cross-fades by state name), Sit_Idle_A default.</summary>
        public static AnimatorController EnsureController()
        {
            var clips = LoadClips();
            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath) != null) AssetDatabase.DeleteAsset(ControllerPath);
            var controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            var sm = controller.layers[0].stateMachine;
            var y = 0;
            foreach (var name in MenuHeroActor.AllStates)
            {
                var state = sm.AddState(name, new Vector3(300f, y += 60, 0f));
                state.motion = clips[name];
                state.writeDefaultValues = true;
                if (name == MenuHeroActor.SitIdleA) sm.defaultState = state;
            }

            EditorUtility.SetDirty(controller);
            Log.Add($"controller {ControllerPath}: {MenuHeroActor.AllStates.Length} states");
            return controller;
        }

        // ------------------------------------------------------------------ post

        private static VolumeProfile EnsurePostProfile()
        {
            EnsureFolder(SettingsFolder);
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(PostProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, PostProfilePath);
            }

            foreach (var c in profile.components.ToArray())
            {
                profile.Remove(c.GetType());
                Object.DestroyImmediate(c, true);
            }

            T Add<T>() where T : VolumeComponent
            {
                var c = profile.Add<T>(true);
                c.name = typeof(T).Name;
                AssetDatabase.AddObjectToAsset(c, profile);
                return c;
            }

            // Overrides every component of the game's post profile (both volumes are global; this one has priority).
            Add<Tonemapping>().mode.Override(TonemappingMode.Neutral);
            var bloom = Add<Bloom>();
            bloom.threshold.Override(1.0f);
            bloom.intensity.Override(0.55f);
            bloom.scatter.Override(0.68f);
            bloom.tint.Override(new Color(1f, 0.86f, 0.72f));
            var colour = Add<ColorAdjustments>();
            colour.postExposure.Override(0.0f);
            colour.contrast.Override(12f);
            colour.saturation.Override(8f);
            colour.colorFilter.Override(Color.white);
            var smh = Add<ShadowsMidtonesHighlights>();
            smh.shadows.Override(new Vector4(0.96f, 0.94f, 1.1f, 0f));
            smh.midtones.Override(new Vector4(1f, 1f, 1f, 0f));
            smh.highlights.Override(new Vector4(1.06f, 1.0f, 0.92f, 0f));
            var vignette = Add<Vignette>();
            vignette.intensity.Override(0.3f);
            vignette.smoothness.Override(0.5f);
            vignette.color.Override(new Color(0.08f, 0.04f, 0.1f));
            EditorUtility.SetDirty(profile);
            return profile;
        }

        // ------------------------------------------------------------------ scene

        private static void BuildScene(Mats mats, AnimatorController controller, VolumeProfile profile)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("MenuCamp").transform;
            root.position = MenuCampLayout.CampOrigin;

            // environment
            var envAsset = AssetDatabase.LoadAssetAtPath<GameObject>(EnvironmentModel);
            var env = (GameObject)PrefabUtility.InstantiatePrefab(envAsset, scene);
            PrefabUtility.UnpackPrefabInstance(env, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            env.name = "Environment";
            env.transform.SetParent(root, false);
            Transform lantern = null;
            var tris = 0;
            foreach (var r in env.GetComponentsInChildren<MeshRenderer>(true))
            {
                var backdrop = r.name == "MC_Backdrop";
                r.sharedMaterial = backdrop ? mats.Backdrop : mats.Voxel;
                r.shadowCastingMode = backdrop || r.name == "MC_Ground" ? ShadowCastingMode.Off : ShadowCastingMode.On;
                r.receiveShadows = !backdrop;
                r.lightProbeUsage = LightProbeUsage.Off;
                r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                tris += r.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3;
                if (r.name == "MC_HangingLantern") lantern = r.transform;
            }

            if (lantern == null) throw new InvalidOperationException("world_menucamp.fbx has no MC_HangingLantern");
            lantern.position = root.TransformPoint(HangingLanternHook);
            Log.Add($"environment: {env.transform.childCount} objects, {tris} triangles");

            // campfire: light point and particles
            var fireLight = new GameObject("FireLight").transform;
            fireLight.SetParent(root, false);
            fireLight.localPosition = MenuCampLayout.FirePosition;
            var fx = new GameObject("CampfireFx").transform;
            fx.SetParent(root, false);
            fx.localPosition = new Vector3(0f, 0.08f, 0f);
            BuildFireFx(fx, root, mats);

            // heroes
            var heroes = new List<MenuHeroActor>();
            for (var i = 0; i < Races.Length; i++) heroes.Add(BuildHero(i, root, controller, mats.Voxel));
            BuildWeapons(root, mats.Voxel);

            // sky, light, camera, post
            var skyGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(skyGo.GetComponent<Collider>());
            skyGo.name = "Sky";
            skyGo.transform.SetParent(root, false);
            skyGo.transform.localScale = Vector3.one * 1000f;
            var skyRenderer = skyGo.GetComponent<MeshRenderer>();
            skyRenderer.sharedMaterial = mats.Sky;
            skyRenderer.shadowCastingMode = ShadowCastingMode.Off;
            skyRenderer.receiveShadows = false;

            var sunGo = new GameObject("DuskLight");
            sunGo.transform.SetParent(root, false);
            var sunDir = new Vector3(0.45f, 0.32f, 1f).normalized;   // towards the low sun, a little higher than its glow
            sunGo.transform.localRotation = Quaternion.LookRotation(-sunDir, Vector3.up);
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color32(0xFF, 0xA0, 0x7C, 0xFF);
            sun.intensity = 0.7f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.75f;
            sun.enabled = false;

            // The loader lends the game camera; this inactive camera is used only when the scene runs alone (tests).
            var camGo = new GameObject("StandaloneCamera");
            camGo.transform.SetParent(root, false);
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.16f, 0.11f, 0.24f);
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 900f;
            cam.fieldOfView = MenuCampLayout.Title.Fov;
            var camData = camGo.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;
            camData.antialiasing = AntialiasingMode.None;
            camData.renderShadows = true;
            camGo.AddComponent<AudioListener>();
            var pose = MenuCampLayout.Title;
            camGo.transform.localPosition = pose.Position;
            camGo.transform.localRotation = Quaternion.LookRotation(pose.LookAt - pose.Position);
            camGo.SetActive(false);
            var rigGo = new GameObject("CameraRig");
            rigGo.transform.SetParent(root, false);
            var rig = rigGo.AddComponent<MenuCampCameraRig>();
            rig.Configure(root);

            var volumeGo = new GameObject("PostVolume");
            volumeGo.transform.SetParent(root, false);
            var volume = volumeGo.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 100f;
            volume.sharedProfile = profile;
            volume.enabled = false;

            // stage
            var atmosphere = root.gameObject.AddComponent<MenuCampAtmosphere>();
            atmosphere.Configure(fireLight, lantern);
            var director = root.gameObject.AddComponent<MenuCampDirector>();
            director.Configure(heroes.ToArray(), fireLight);
            var stage = root.gameObject.AddComponent<MenuCampStage>();
            stage.Configure(root, rig, camGo, sun, new Behaviour[] { volume }, heroes.ToArray(), director, atmosphere, fireLight);

            EnsureFolder("Assets/_Project/Scenes/");
            if (!EditorSceneManager.SaveScene(scene, MenuCampLayout.ScenePath)) throw new InvalidOperationException("Could not save " + MenuCampLayout.ScenePath);
            Log.Add("scene " + MenuCampLayout.ScenePath + " saved");
        }

        private static MenuHeroActor BuildHero(int seat, Transform root, AnimatorController controller, Material voxel)
        {
            var (race, fbx, scale, greeting) = Races[seat];
            var go = new GameObject("Hero_" + race.Substring(race.IndexOf('.') + 1));
            go.transform.SetParent(root, false);
            go.transform.localPosition = MenuCampLayout.HeroPosition(seat);
            go.transform.localRotation = Quaternion.Euler(0f, MenuCampLayout.SeatedYaw(seat), 0f);
            var capsule = go.AddComponent<CapsuleCollider>();
            capsule.isTrigger = true;
            capsule.center = new Vector3(0f, 0.72f, -0.1f);
            capsule.height = 1.55f;
            capsule.radius = 0.4f;

            var turn = new GameObject("Turn").transform;
            turn.SetParent(go.transform, false);
            var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(HeroModel) ?? throw new InvalidOperationException("Missing " + HeroModel);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, go.scene);
            PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            model.name = "Model";
            model.transform.SetParent(turn, false);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = Vector3.one * scale;

            if (fbx != null)
            {
                var source = AssetDatabase.LoadAssetAtPath<GameObject>(fbx) ?? throw new InvalidOperationException("Missing " + fbx);
                var meshes = source.GetComponentsInChildren<MeshFilter>(true).ToDictionary(f => f.gameObject.name, f => f.sharedMesh);
                foreach (var f in model.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (!meshes.TryGetValue(f.gameObject.name, out var mesh) || mesh == null) throw new InvalidOperationException($"{fbx} has no part {f.gameObject.name}");
                    f.sharedMesh = mesh;
                }
            }

            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                r.sharedMaterials = Enumerable.Repeat(voxel, r.sharedMaterials.Length).ToArray();
                r.shadowCastingMode = ShadowCastingMode.On;
                r.lightProbeUsage = LightProbeUsage.Off;
                r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }

            var animator = model.GetComponent<Animator>() ?? model.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var head = FindDeep(model.transform, "Head") ?? throw new InvalidOperationException("Hero rig has no Head bone");

            var actor = go.AddComponent<MenuHeroActor>();
            actor.Configure(race, seat, animator, turn, head, greeting);
            Log.Add($"hero {race}: seat {seat} at {go.transform.localPosition:F2}, yaw {MenuCampLayout.SeatedYaw(seat):F0}, scale {scale}, greeting {greeting}");
            return actor;
        }

        private static void BuildWeapons(Transform root, Material voxel)
        {
            void Place(string fbx, string name, Vector3 pos, Vector3 euler)
            {
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
                if (asset == null)
                {
                    Log.Add("weapon prop skipped (missing): " + fbx);
                    return;
                }

                var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, root.gameObject.scene);
                PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                go.name = name;
                go.transform.SetParent(root, false);
                go.transform.localPosition = pos;
                go.transform.localRotation = Quaternion.Euler(euler);
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                {
                    r.sharedMaterials = Enumerable.Repeat(voxel, r.sharedMaterials.Length).ToArray();
                    r.lightProbeUsage = LightProbeUsage.Off;
                    r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                }

                var b = go.GetComponentsInChildren<Renderer>().Select(r => r.bounds).Aggregate((a, c) =>
                {
                    a.Encapsulate(c);
                    return a;
                });
                Log.Add($"prop {name}: bounds size {b.size:F2}");
            }

            const string weapons = "Assets/_Project/ArtDirection/Models/Weapons/";
            // Stuck in the ground blade down, gold guard and pommel up (the blade tip is ~0.15 m deep): reads as a sword.
            // Was lying behind the lantern pole with the hilt hidden, which read as a stick.
            Place(weapons + "AD_Sword.fbx", "Prop_Sword", new Vector3(-1.62f, 0.755f, -0.05f), new Vector3(174f, 25f, 7f));
            Place(weapons + "AD_Staff.fbx", "Prop_Staff", new Vector3(0.55f, 0.0f, 1.95f), new Vector3(8f, -10f, -6f));
            Place(weapons + "AD_Axe.fbx", "Prop_Axe", new Vector3(2.0f, 0.34f, -0.85f), new Vector3(14f, -40f, 0f));
        }

        // ------------------------------------------------------------------ particles

        private static ParticleSystem Particles(string name, Transform parent, Vector3 localPos, Material mat, int max)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.sortingFudge = 0f;
            var main = ps.main;
            main.loop = true;
            main.prewarm = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = max;
            main.startColor = Color.white;
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.rotation = new Vector3(-90f, 0f, 0f);
            return ps;
        }

        private static Gradient Grad(params (float t, Color c)[] keys)
        {
            var g = new Gradient();
            g.SetKeys(keys.Select(k => new GradientColorKey(k.c, k.t)).ToArray(), keys.Select(k => new GradientAlphaKey(k.c.a, k.t)).ToArray());
            return g;
        }

        private static void BuildFireFx(Transform fx, Transform root, Mats mats)
        {
            // flame squares
            var flame = Particles("Flames", fx, Vector3.zero, mats.FireSquare, 60);
            var m = flame.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.8f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 0.75f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.22f); // readable pixel flames (was 0.08-0.17: a dim heap)
            m.gravityModifier = -0.08f;
            var sh = flame.shape;
            sh.radius = 0.2f;
            sh.angle = 6f;
            var em = flame.emission;
            em.rateOverTime = 36f;
            var sol = flame.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.8f), new Keyframe(0.25f, 1f), new Keyframe(1f, 0.15f)));
            var col = flame.colorOverLifetime;
            col.enabled = true;
            col.color = Grad((0f, new Color(1f, 0.93f, 0.55f, 1f)), (0.3f, new Color(1f, 0.62f, 0.16f, 1f)), (0.7f, new Color(0.9f, 0.24f, 0.07f, 0.8f)), (1f, new Color(0.5f, 0.1f, 0.05f, 0f)));
            var noise = flame.noise;
            noise.enabled = true;
            noise.strength = 0.35f;
            noise.frequency = 2.2f;
            noise.scrollSpeed = 1.2f;

            // soft core glow
            var glow = Particles("CoreGlow", fx, new Vector3(0f, 0.12f, 0f), mats.FireSoft, 8);
            m = glow.main;
            m.startLifetime = 0.6f;
            m.startSpeed = 0.05f;
            m.startSize = new ParticleSystem.MinMaxCurve(0.55f, 0.75f); // was 0.9-1.2: washed out the elf behind the fire
            em = glow.emission;
            em.rateOverTime = 9f;
            sh = glow.shape;
            sh.radius = 0.05f;
            col = glow.colorOverLifetime;
            col.enabled = true;
            col.color = Grad((0f, new Color(1f, 0.55f, 0.2f, 0f)), (0.4f, new Color(1f, 0.5f, 0.18f, 0.16f)), (1f, new Color(1f, 0.4f, 0.1f, 0f)));

            // sparks
            var sparks = Particles("Sparks", fx, new Vector3(0f, 0.15f, 0f), mats.FireSquare, 30);
            m = sparks.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(1.0f, 2.0f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(0.7f, 1.9f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.022f, 0.042f);
            m.gravityModifier = -0.06f;
            sh = sparks.shape;
            sh.radius = 0.14f;
            sh.angle = 18f;
            em = sparks.emission;
            em.rateOverTime = 5f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0.4f, 3, 6, 0, 1.9f) { probability = 0.6f } });
            noise = sparks.noise;
            noise.enabled = true;
            noise.strength = 0.6f;
            noise.frequency = 1.4f;
            col = sparks.colorOverLifetime;
            col.enabled = true;
            col.color = Grad((0f, new Color(1f, 0.9f, 0.5f, 1f)), (0.5f, new Color(1f, 0.55f, 0.15f, 0.9f)), (1f, new Color(1f, 0.3f, 0.05f, 0f)));
            sol = sparks.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.4f));

            // smoke
            var smoke = Particles("Smoke", fx, new Vector3(0f, 0.85f, 0f), mats.Smoke, 16);
            m = smoke.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(4f, 5.2f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(0.28f, 0.42f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.3f, 0.45f);
            m.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
            sh = smoke.shape;
            sh.radius = 0.12f;
            sh.angle = 8f;
            em = smoke.emission;
            em.rateOverTime = 2.6f;
            sol = smoke.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.4f, 1f, 1f));
            m.startSizeMultiplier = 1f;
            var vel = smoke.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0.1f, 0.16f);
            vel.y = new ParticleSystem.MinMaxCurve(0f, 0f);
            vel.z = new ParticleSystem.MinMaxCurve(0.02f, 0.05f);
            col = smoke.colorOverLifetime;
            col.enabled = true;
            col.color = Grad((0f, new Color(0.42f, 0.36f, 0.42f, 0f)), (0.15f, new Color(0.4f, 0.35f, 0.42f, 0.3f)), (1f, new Color(0.45f, 0.42f, 0.55f, 0f)));
            noise = smoke.noise;
            noise.enabled = true;
            noise.strength = 0.12f;
            noise.frequency = 0.5f;
            var smokeSize = smoke.sizeOverLifetime;
            smokeSize.size = new ParticleSystem.MinMaxCurve(3.2f, AnimationCurve.EaseInOut(0f, 0.3f, 1f, 1f));

            // fireflies around the camp
            var flies = Particles("Fireflies", root, new Vector3(0f, 0.9f, 2.2f), mats.FireSoft, 14);
            m = flies.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(6f, 9f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.08f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.075f);
            sh = flies.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.rotation = Vector3.zero;
            sh.scale = new Vector3(9f, 1.4f, 6f);
            em = flies.emission;
            em.rateOverTime = 1.5f;
            noise = flies.noise;
            noise.enabled = true;
            noise.strength = 0.3f;
            noise.frequency = 0.35f;
            col = flies.colorOverLifetime;
            col.enabled = true;
            col.color = Grad((0f, new Color(0.85f, 1f, 0.45f, 0f)), (0.2f, new Color(0.85f, 1f, 0.45f, 0.9f)), (0.45f, new Color(0.8f, 1f, 0.4f, 0.25f)),
                (0.7f, new Color(0.85f, 1f, 0.45f, 0.85f)), (1f, new Color(0.85f, 1f, 0.45f, 0f)));

            // lantern halos (one long-lived soft sprite each, overlapping)
            var glows = LanternGlows.Concat(new[] { HangingLanternHook + new Vector3(0f, -0.83f, 0f) }).ToArray();
            for (var i = 0; i < glows.Length; i++)
            {
                var halo = Particles("LanternHalo" + i, root, glows[i], mats.FireSoft, 3);
                m = halo.main;
                m.startLifetime = 2f;
                m.startSpeed = 0f;
                m.startSize = new ParticleSystem.MinMaxCurve(0.5f, 0.6f);
                m.simulationSpace = ParticleSystemSimulationSpace.Local;
                sh = halo.shape;
                sh.enabled = false;
                em = halo.emission;
                em.rateOverTime = 1.5f;
                col = halo.colorOverLifetime;
                col.enabled = true;
                col.color = Grad((0f, new Color(1f, 0.75f, 0.4f, 0f)), (0.5f, new Color(1f, 0.72f, 0.38f, 0.3f)), (1f, new Color(1f, 0.7f, 0.35f, 0f)));
            }

            var lanternHalo = root.Find("LanternHalo2");
            var hanging = root.Find("Environment/MC_HangingLantern");
            if (lanternHalo != null && hanging != null)
            {
                // the hanging lantern's halo swings with it
                lanternHalo.SetParent(hanging, true);
            }
        }

        // ------------------------------------------------------------------ build settings

        private static void EnsureBuildSettings()
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            var existing = scenes.FindIndex(s => s.path == MenuCampLayout.ScenePath);
            if (existing >= 0)
            {
                scenes[existing] = new EditorBuildSettingsScene(MenuCampLayout.ScenePath, true);
            }
            else
            {
                scenes.Add(new EditorBuildSettingsScene(MenuCampLayout.ScenePath, true));
            }

            EditorBuildSettings.scenes = scenes.ToArray();
            Log.Add("Build Settings: " + string.Join(", ", scenes.Select((s, i) => $"[{i}] {s.path}")));
        }

        // ------------------------------------------------------------------ helpers

        public static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t)
            {
                var f = FindDeep(c, name);
                if (f != null) return f;
            }

            return null;
        }

        private static void EnsureFolder(string folder)
        {
            folder = folder.TrimEnd('/');
            if (AssetDatabase.IsValidFolder(folder)) return;
            var parent = folder.Substring(0, folder.LastIndexOf('/'));
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, folder.Substring(folder.LastIndexOf('/') + 1));
        }
    }
}

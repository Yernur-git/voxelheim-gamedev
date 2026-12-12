using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Voxelheim.ArtDirection.Polish;
using Voxelheim.Combat;
using Voxelheim.Player;
using Object = UnityEngine.Object;

namespace Voxelheim.ArtDirection.EditorTools
{
    /// <summary>
    /// Final polish of the hero's combat and movement, applied IN PLACE (asset GUIDs and the prefab stay, so the Game
    /// scene keeps working without a rebuild):
    /// <list type="bullet">
    /// <item>hero controller: seven attack states (sword A/B/C combo, axe A/B, staff casts A/B) on the new clips of
    /// AD_HeroAnim.fbx, selected by AttackClip (<see cref="HeroAnimationPolish.AttackClipIndex"/>);</item>
    /// <item>timing table: the staff hit window moves to 0.30-0.40 s (bolt flight; see <see cref="BuildTimingTable"/>);</item>
    /// <item>FX prefabs: staff bolt, arcane impact, staff release flash, step / land / roll dust, axe slam;</item>
    /// <item>PlayerHero_AD.prefab: <see cref="StaffMagicFx"/>, <see cref="MovementFx"/> and the new CombatFeel fields.</item>
    /// </list>
    /// Batch: -executeMethod Voxelheim.ArtDirection.EditorTools.AnimationPolishBuilder.ApplyFinalPolish
    /// (GameContentBuild runs it right after ArtPlayableBuilder.BuildRaceLooksAndWeapons).
    /// </summary>
    public static partial class AnimationPolishBuilder
    {
        public sealed class FinalFx
        {
            public MagicBolt Bolt;
            public GameObject ArcaneImpact;
            public GameObject StaffRelease;
            public GameObject StepDust;
            public GameObject LandDust;
            public GameObject RollDust;
            public GameObject AxeSlam;
        }

        [MenuItem("Voxelheim/Art Direction/Final polish: combat and movement feel")]
        public static void ApplyFinalPolish()
        {
            PatchHeroController();
            BuildTimingTable();
            var fx = BuildFinalFx();
            var path = ArtPlayableBuilder.HeroVariantPath;
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                WireFinal(root, fx);
                PrefabUtility.SaveAsPrefabAsset(root, path, out var ok);
                if (!ok) throw new InvalidOperationException("Could not save " + path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            AssetDatabase.SaveAssets();
            Log("FINAL_POLISH applied: controller, timing, fx, " + path);
        }

        /// <summary>Makes the controller's attack states match <see cref="AttackStates"/> without recreating the asset.</summary>
        public static void PatchHeroController()
        {
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(HeroControllerPath) ?? throw new InvalidOperationException("Missing " + HeroControllerPath);
            var clips = Clips(HeroFbx);
            var sm = ctrl.layers[0].stateMachine;
            AnimatorState Find(string name) => sm.states.Select(s => s.state).FirstOrDefault(s => s.name == name);
            var idle = Find("Idle") ?? throw new InvalidOperationException("Idle state missing");
            var loco = Find(PlayerAnimationDriver.LocomotionState) ?? throw new InvalidOperationException("Locomotion state missing");

            // the any-state entries into attacks are rebuilt (index conditions change); death / dodge / casts stay
            foreach (var t in sm.anyStateTransitions.Where(t => t.destinationState != null && t.destinationState.tag == "Attack").ToArray())
                sm.RemoveAnyStateTransition(t);

            for (var i = 0; i < AttackStates.Length; i++)
            {
                var s = Find(AttackStates[i]);
                if (s == null)
                {
                    s = sm.AddState(AttackStates[i]);
                    ExitToGround(s, loco, idle, AttackExit[i], 0.16f);
                    Go(s, loco, 0.2f, AttackExit[i] * 0.62f).AddCondition(AnimatorConditionMode.Greater, 2.2f, "MoveSpeed");
                }

                s.motion = Clip(clips, AttackClips[i]);
                s.tag = "Attack";
                var t = Any(sm, s, 0.04f, true);
                t.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
                t.AddCondition(AnimatorConditionMode.Equals, i, "AttackClip");
                t.AddCondition(AnimatorConditionMode.IfNot, 0f, "Dead");
                EditorUtility.SetDirty(s);
            }

            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
            Log("HERO_CONTROLLER_PATCHED attacks=" + string.Join(",", AttackStates.Select((n, i) => n + "=" + AttackClips[i])));
        }

        private static ParticleSystem Looping(ParticleSystem ps)
        {
            var main = ps.main;
            main.loop = true;
            main.duration = 1f;
            return ps;
        }

        private static Transform Up(ParticleSystem ps)
        {
            ps.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f); // cone axis (+Z) to world up
            return ps.transform;
        }

        public static FinalFx BuildFinalFx()
        {
            System.IO.Directory.CreateDirectory(FxDir);
            var trailShader = Shader.Find("Voxelheim/ArtDirection/WeaponTrail");
            var fxShader = Shader.Find("Voxelheim/ArtDirection/FxParticle");
            if (trailShader == null || fxShader == null) throw new InvalidOperationException("AD fx shaders not compiled");
            var glow = AssetDatabase.LoadAssetAtPath<Material>(MaterialsDir + "/M_AD_FxGlow.mat") ?? throw new InvalidOperationException("Run BuildFx first (M_AD_FxGlow)");
            var chips = AssetDatabase.LoadAssetAtPath<Material>(MaterialsDir + "/M_AD_FxChips.mat") ?? throw new InvalidOperationException("Run BuildFx first (M_AD_FxChips)");
            var arcaneTrail = Mat("M_AD_ArcaneTrail", trailShader, m => { m.SetFloat("_Intensity", 1.9f); m.SetFloat("_EdgePower", 0.4f); m.renderQueue = 3100; });
            var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            var fx = new FinalFx();

            var arcane = new Color(0.69f, 0.45f, 1f);
            var arcaneLight = new Color(0.89f, 0.78f, 1f);
            var arcaneCyan = new Color(0.55f, 0.85f, 1f);
            var dust = new Color(0.86f, 0.8f, 0.68f, 0.32f);
            var dustB = new Color(0.78f, 0.72f, 0.6f, 0.24f);
            var earth = new Color(0.42f, 0.32f, 0.2f);
            var grass = new Color(0.45f, 0.62f, 0.25f);

            // -- arcane impact: violet flash, a ring on the target, sparks and rising motes
            var impact = new GameObject("FX_AD_ArcaneImpact");
            AddSystem(impact.transform, new Ps { Name = "Flash", Count = 1, Life = new Vector2(0.1f, 0.1f), Size = new Vector2(1.2f, 1.2f), ColorA = new Color(arcaneLight.r, arcaneLight.g, arcaneLight.b, 0.95f), ColorB = new Color(arcane.r, arcane.g, arcane.b, 0.95f), Shape = ParticleSystemShapeType.Sphere, Radius = 0.01f, Mode = ParticleSystemRenderMode.Billboard, Material = glow, Grow = true, Duration = 0.12f }, cube);
            AddSystem(impact.transform, new Ps { Name = "Sparks", Count = 12, Life = new Vector2(0.15f, 0.3f), Speed = new Vector2(3f, 6.5f), Size = new Vector2(0.04f, 0.08f), ColorA = arcane, ColorB = arcaneCyan, EndColor = new Color(0.4f, 0.2f, 0.9f), Gravity = 0.6f, Shape = ParticleSystemShapeType.Sphere, Radius = 0.12f, Mode = ParticleSystemRenderMode.Stretch, Stretch = 0.05f, Material = glow, Drag = 3f, Duration = 0.35f }, cube);
            AddSystem(impact.transform, new Ps { Name = "Motes", Count = 7, Life = new Vector2(0.4f, 0.65f), Speed = new Vector2(0.3f, 0.9f), Size = new Vector2(0.07f, 0.12f), ColorA = arcaneLight, ColorB = arcane, Gravity = -0.5f, Shape = ParticleSystemShapeType.Sphere, Radius = 0.3f, Mode = ParticleSystemRenderMode.Billboard, Material = glow, Drag = 1.5f, Duration = 0.7f }, cube);
            AddSystem(impact.transform, new Ps { Name = "Shards", Count = 4, Life = new Vector2(0.3f, 0.45f), Speed = new Vector2(1.5f, 3f), Size = new Vector2(0.05f, 0.08f), ColorA = arcane, ColorB = arcaneLight, Gravity = 2f, Shape = ParticleSystemShapeType.Sphere, Radius = 0.1f, Material = chips, Cubes = true, Duration = 0.5f }, cube);
            fx.ArcaneImpact = SavePrefab(impact, FxDir + "/FX_AD_ArcaneImpact.prefab");

            // -- staff release: a flash and a few sparks at the staff head
            var release = new GameObject("FX_AD_StaffRelease");
            AddSystem(release.transform, new Ps { Name = "Flash", Count = 1, Life = new Vector2(0.09f, 0.09f), Size = new Vector2(0.75f, 0.75f), ColorA = new Color(arcaneLight.r, arcaneLight.g, arcaneLight.b, 0.9f), ColorB = new Color(arcaneLight.r, arcaneLight.g, arcaneLight.b, 0.9f), Shape = ParticleSystemShapeType.Sphere, Radius = 0.01f, Mode = ParticleSystemRenderMode.Billboard, Material = glow, Duration = 0.1f }, cube);
            AddSystem(release.transform, new Ps { Name = "Sparks", Count = 7, Life = new Vector2(0.12f, 0.25f), Speed = new Vector2(2f, 4f), Size = new Vector2(0.03f, 0.06f), ColorA = arcane, ColorB = arcaneCyan, Shape = ParticleSystemShapeType.Cone, Angle = 35f, Radius = 0.05f, Mode = ParticleSystemRenderMode.Stretch, Stretch = 0.04f, Material = glow, Drag = 3f, Duration = 0.3f }, cube);
            fx.StaffRelease = SavePrefab(release, FxDir + "/FX_AD_StaffRelease.prefab");

            // -- the bolt: glowing core, sparkle wake and a short ribbon trail
            var boltGo = new GameObject("FX_AD_StaffBolt");
            var trail = boltGo.AddComponent<TrailRenderer>();
            trail.sharedMaterial = arcaneTrail;
            trail.time = 0.16f;
            trail.minVertexDistance = 0.05f;
            trail.widthCurve = new AnimationCurve(new Keyframe(0f, 0.28f), new Keyframe(1f, 0f));
            trail.colorGradient = Fade(new Color(0.85f, 0.7f, 1f, 0.95f), new Color(0.45f, 0.25f, 1f, 0f), 0.05f);
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.alignment = LineAlignment.View;
            var core = Looping(AddSystem(boltGo.transform, new Ps { Name = "Core", Count = 0, RateOverTime = 45f, Life = new Vector2(0.1f, 0.14f), Size = new Vector2(0.38f, 0.48f), ColorA = arcaneLight, ColorB = new Color(1f, 1f, 1f), Shape = ParticleSystemShapeType.Sphere, Radius = 0.01f, Mode = ParticleSystemRenderMode.Billboard, Material = glow, Local = true }, cube));
            var wake = Looping(AddSystem(boltGo.transform, new Ps { Name = "Wake", Count = 0, RateOverTime = 70f, Life = new Vector2(0.18f, 0.32f), Speed = new Vector2(0.2f, 0.6f), Size = new Vector2(0.05f, 0.09f), ColorA = arcane, ColorB = arcaneCyan, EndColor = new Color(0.35f, 0.2f, 0.9f), Gravity = -0.2f, Shape = ParticleSystemShapeType.Sphere, Radius = 0.1f, Mode = ParticleSystemRenderMode.Billboard, Material = glow }, cube));
            var bolt = boltGo.AddComponent<MagicBolt>();
            bolt.Configure(trail, new[] { core, wake }, fx.ArcaneImpact);
            fx.Bolt = SavePrefab(boltGo, FxDir + "/FX_AD_StaffBolt.prefab").GetComponent<MagicBolt>();

            // -- dust: a puff at a running foot, a ring on landing, a burst behind a roll, the axe's slam
            var step = new GameObject("FX_AD_StepDust");
            Up(AddSystem(step.transform, new Ps { Name = "Dust", Count = 3, Life = new Vector2(0.3f, 0.45f), Speed = new Vector2(0.25f, 0.6f), Size = new Vector2(0.16f, 0.26f), ColorA = dust, ColorB = dustB, Shape = ParticleSystemShapeType.Cone, Angle = 60f, Radius = 0.08f, Mode = ParticleSystemRenderMode.Billboard, Material = glow, Grow = true, Drag = 2.5f, Duration = 0.5f }, cube));
            Up(AddSystem(step.transform, new Ps { Name = "Bits", Count = 2, Life = new Vector2(0.25f, 0.35f), Speed = new Vector2(0.8f, 1.4f), Size = new Vector2(0.035f, 0.05f), ColorA = earth, ColorB = grass, Gravity = 2.5f, Shape = ParticleSystemShapeType.Cone, Angle = 35f, Radius = 0.05f, Material = chips, Cubes = true, Duration = 0.4f }, cube));
            fx.StepDust = SavePrefab(step, FxDir + "/FX_AD_StepDust.prefab");

            var land = new GameObject("FX_AD_LandDust");
            Up(AddSystem(land.transform, new Ps { Name = "Ring", Count = 12, Life = new Vector2(0.35f, 0.55f), Speed = new Vector2(1.6f, 2.8f), Size = new Vector2(0.22f, 0.36f), ColorA = dust, ColorB = dustB, Shape = ParticleSystemShapeType.Cone, Angle = 84f, Radius = 0.25f, Mode = ParticleSystemRenderMode.Billboard, Material = glow, Grow = true, Drag = 5f, Duration = 0.6f }, cube));
            Up(AddSystem(land.transform, new Ps { Name = "Bits", Count = 6, Life = new Vector2(0.3f, 0.5f), Speed = new Vector2(1.2f, 2.4f), Size = new Vector2(0.04f, 0.07f), ColorA = earth, ColorB = grass, Gravity = 3f, Shape = ParticleSystemShapeType.Cone, Angle = 55f, Radius = 0.2f, Material = chips, Cubes = true, Duration = 0.55f }, cube));
            fx.LandDust = SavePrefab(land, FxDir + "/FX_AD_LandDust.prefab");

            var roll = new GameObject("FX_AD_RollDust");
            AddSystem(roll.transform, new Ps { Name = "Dust", Count = 7, Life = new Vector2(0.35f, 0.55f), Speed = new Vector2(0.8f, 1.8f), Size = new Vector2(0.2f, 0.32f), ColorA = dust, ColorB = dustB, Shape = ParticleSystemShapeType.Cone, Angle = 50f, Radius = 0.2f, Mode = ParticleSystemRenderMode.Billboard, Material = glow, Grow = true, Drag = 4f, Duration = 0.6f }, cube);
            AddSystem(roll.transform, new Ps { Name = "Bits", Count = 4, Life = new Vector2(0.3f, 0.45f), Speed = new Vector2(1.2f, 2.2f), Size = new Vector2(0.035f, 0.06f), ColorA = earth, ColorB = grass, Gravity = 3f, Shape = ParticleSystemShapeType.Cone, Angle = 40f, Radius = 0.1f, Material = chips, Cubes = true, Duration = 0.5f }, cube);
            fx.RollDust = SavePrefab(roll, FxDir + "/FX_AD_RollDust.prefab");

            var slam = new GameObject("FX_AD_AxeSlam");
            Up(AddSystem(slam.transform, new Ps { Name = "Ring", Count = 14, Life = new Vector2(0.4f, 0.65f), Speed = new Vector2(2f, 3.6f), Size = new Vector2(0.26f, 0.42f), ColorA = dust, ColorB = dustB, Shape = ParticleSystemShapeType.Cone, Angle = 82f, Radius = 0.3f, Mode = ParticleSystemRenderMode.Billboard, Material = glow, Grow = true, Drag = 5f, Duration = 0.7f }, cube));
            Up(AddSystem(slam.transform, new Ps { Name = "Chunks", Count = 9, Life = new Vector2(0.45f, 0.7f), Speed = new Vector2(2.2f, 4f), Size = new Vector2(0.06f, 0.11f), ColorA = earth, ColorB = grass, Gravity = 3.2f, Shape = ParticleSystemShapeType.Cone, Angle = 35f, Radius = 0.25f, Material = chips, Cubes = true, Duration = 0.7f }, cube));
            fx.AxeSlam = SavePrefab(slam, FxDir + "/FX_AD_AxeSlam.prefab");

            AssetDatabase.SaveAssets();
            Log("FINAL_FX bolt, arcane impact, staff release, step/land/roll dust, axe slam in " + FxDir);
            return fx;
        }

        /// <summary>Adds / configures the final-polish components on the hero variant (prefab contents).</summary>
        public static void WireFinal(GameObject root, FinalFx fx)
        {
            var model = root.transform.Find("ModelPivot/ModelAD") ?? throw new InvalidOperationException("ModelPivot/ModelAD missing");
            var weapons = root.GetComponent<WeaponAttachment>();

            var staff = root.GetComponent<StaffMagicFx>();
            if (staff == null) staff = root.AddComponent<StaffMagicFx>();
            staff.Configure(fx.Bolt, fx.StaffRelease, weapons);
            EditorUtility.SetDirty(staff);

            var movement = root.GetComponent<MovementFx>();
            if (movement == null) movement = root.AddComponent<MovementFx>();
            movement.Configure(fx.StepDust, fx.LandDust, fx.RollDust, PlayerContentBuilderFind(model, "Foot.L"), PlayerContentBuilderFind(model, "Foot.R"));
            EditorUtility.SetDirty(movement);

            var feel = root.GetComponent<CombatFeel>();
            if (feel == null) throw new InvalidOperationException("Hero has no CombatFeel (run BuildAll first)");
            feel.ConfigureFinal(fx.AxeSlam); // sounds: SoundCues only (no direct AudioSource playback)
            EditorUtility.SetDirty(feel);
        }
    }
}

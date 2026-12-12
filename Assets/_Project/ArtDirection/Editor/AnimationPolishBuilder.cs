using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Voxelheim.ArtDirection.Polish;
using Voxelheim.Combat;
using Voxelheim.Enemies;
using Voxelheim.Player;
using Object = UnityEngine.Object;

namespace Voxelheim.ArtDirection.EditorTools
{
    /// <summary>
    /// Animation &amp; Combat Polish assets for the ArtPlayable demo: the hero and goblin animator
    /// controllers built on the new clips (AD_HeroAnim.fbx / AD_GoblinAnim.fbx), the per-weapon melee
    /// timing table, hit / spell particle prefabs, trail materials and the AD fireball variant.
    /// Only files under Assets/_Project/ArtDirection are written; the game's assets are read, not changed.
    ///
    /// Hero controller - same parameter names as the game's (Speed, MoveAnimSpeed, Grounded, Dead,
    /// Jump/Attack/Dodge/Cast/Hit) so PlayerAnimationDriver drives it unchanged; HeroAnimationPolish adds
    /// MoveSpeed, LocoRate, VerticalSpeed, AttackClip and Spell. States: Idle, Locomotion (Walk/Run/Sprint
    /// by m/s), Airborne (Rise/Apex/Fall by vertical speed), Land, Dodge, Death, six attack states tagged
    /// "Attack" (one per weapon and variant), two cast states tagged "Cast"; an additive layer plays Hit.
    /// </summary>
    public static partial class AnimationPolishBuilder
    {
        private const string Root = "Assets/_Project/ArtDirection";
        public const string HeroFbx = Root + "/Models/Rigged/AD_HeroAnim.fbx";
        public const string GoblinFbx = Root + "/Models/Rigged/AD_GoblinAnim.fbx";
        private const string AnimationDir = Root + "/Animation";
        private const string FxDir = Root + "/Prefabs/Fx";
        private const string MaterialsDir = Root + "/Materials";
        private const string SfxDir = Root + "/Audio/SFX";
        public const string HeroControllerPath = AnimationDir + "/AC_PlayerHero_ADPolish.controller";
        public const string GoblinControllerPath = AnimationDir + "/AC_enemy_goblin_raider_ADPolish.controller";
        public const string TimingPath = Root + "/Data/AD_MeleeTiming.asset";
        public const string FireballVariantPath = Root + "/Prefabs/Fireball_AD.prefab";
        private const string GameFireball = "Assets/_Project/Combat/Prefabs/Fireball.prefab";

        // AttackClip value = index (HeroAnimationPolish.AttackClipIndex): sword combo A, B, C (finisher), axe A, B,
        // staff casts A (bolt) and B (wave). The staff states play the casting clips since the final polish.
        public static readonly string[] AttackStates = { "Attack_Sword_A", "Attack_Sword_B", "Attack_Sword_C", "Attack_Axe_A", "Attack_Axe_B", "Attack_Staff_A", "Attack_Staff_B" };
        private static readonly string[] AttackClips = { "Sword_A", "Sword_B", "Sword_C", "Axe_A", "Axe_B", "Staff_Cast_A", "Staff_Cast_B" };
        // normalized exit time of each attack (follow-through finished) and when moving may cut it short
        private static readonly float[] AttackExit = { 0.82f, 0.82f, 0.86f, 0.84f, 0.84f, 0.84f, 0.84f };

        private static void Log(string m) => Debug.Log("ADPOLISH " + m);

        // ------------------------------------------------------------------ clips

        private static Dictionary<string, AnimationClip> Clips(string fbx)
        {
            var clips = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__", StringComparison.Ordinal))
                .ToDictionary(c => c.name, c => c);
            if (clips.Count == 0) throw new InvalidOperationException("No clips in " + fbx);
            return clips;
        }

        private static AnimationClip Clip(Dictionary<string, AnimationClip> clips, string name) =>
            clips.TryGetValue(name, out var c) ? c : throw new InvalidOperationException("Missing clip " + name);

        private static AnimatorController NewController(string path)
        {
            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(path) != null) AssetDatabase.DeleteAsset(path);
            return AnimatorController.CreateAnimatorControllerAtPath(path);
        }

        private static AnimatorStateTransition Go(AnimatorState from, AnimatorState to, float duration, float exitTime = -1f)
        {
            var t = from.AddTransition(to);
            t.hasExitTime = exitTime >= 0f;
            t.exitTime = Mathf.Max(0f, exitTime);
            t.duration = duration;
            t.hasFixedDuration = true;
            return t;
        }

        private static AnimatorStateTransition Any(AnimatorStateMachine sm, AnimatorState to, float duration, bool toSelf)
        {
            var t = sm.AddAnyStateTransition(to);
            t.hasExitTime = false;
            t.duration = duration;
            t.hasFixedDuration = true;
            t.canTransitionToSelf = toSelf;
            return t;
        }

        /// <summary>Leaves `state` for Locomotion or Idle, whichever matches the current speed.</summary>
        private static void ExitToGround(AnimatorState state, AnimatorState loco, AnimatorState idle, float exitTime, float duration)
        {
            Go(state, loco, duration, exitTime).AddCondition(AnimatorConditionMode.Greater, 0.15f, "MoveSpeed");
            Go(state, idle, duration, exitTime).AddCondition(AnimatorConditionMode.Less, 0.15f, "MoveSpeed");
        }

        private static void AddHitLayer(AnimatorController ctrl, AnimationClip hit, string trigger, float duration)
        {
            var sm = new AnimatorStateMachine { name = "HitReact", hideFlags = HideFlags.HideInHierarchy };
            AssetDatabase.AddObjectToAsset(sm, ctrl);
            ctrl.AddLayer(new AnimatorControllerLayer { name = "HitReact", stateMachine = sm, blendingMode = AnimatorLayerBlendingMode.Additive, defaultWeight = 1f });
            var empty = sm.AddState("Empty");
            var state = sm.AddState("Hit");
            state.motion = hit;
            sm.defaultState = empty;
            var t = Any(sm, state, duration, true);
            t.AddCondition(AnimatorConditionMode.If, 0f, trigger);
            Go(state, empty, 0.06f, 0.94f);
        }

        // ------------------------------------------------------------------ hero

        public static AnimatorController BuildHeroController()
        {
            var clips = Clips(HeroFbx);
            var ctrl = NewController(HeroControllerPath);
            foreach (var p in new[] { "Speed", "MoveAnimSpeed", "MoveSpeed", "VerticalSpeed" }) ctrl.AddParameter(p, AnimatorControllerParameterType.Float);
            ctrl.AddParameter(new AnimatorControllerParameter { name = "LocoRate", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
            ctrl.AddParameter("Grounded", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Dead", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("AttackClip", AnimatorControllerParameterType.Int);
            ctrl.AddParameter("Spell", AnimatorControllerParameterType.Int);
            foreach (var t in new[] { "Jump", "Attack", "Dodge", "Cast", "Hit" }) ctrl.AddParameter(t, AnimatorControllerParameterType.Trigger);
            ctrl.parameters = ctrl.parameters.Select(p => { if (p.name == "Grounded") p.defaultBool = true; return p; }).ToArray();

            var sm = ctrl.layers[0].stateMachine;
            var idle = sm.AddState("Idle", new Vector3(250, 0));
            idle.motion = Clip(clips, "Idle");
            var loco = ctrl.CreateBlendTreeInController(PlayerAnimationDriver.LocomotionState, out var tree, 0);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = "MoveSpeed";
            tree.useAutomaticThresholds = false;
            tree.AddChild(Clip(clips, "Walk"), 0f);   // slow: the walk played slower (LocoRate)
            tree.AddChild(Clip(clips, "Walk"), 1.25f);
            tree.AddChild(Clip(clips, "Run"), 4.5f);
            tree.AddChild(Clip(clips, "Sprint"), 7f);
            loco.speedParameterActive = true;
            loco.speedParameter = "LocoRate";
            sm.defaultState = idle;

            var air = ctrl.CreateBlendTreeInController("Airborne", out var airTree, 0);
            airTree.blendType = BlendTreeType.Simple1D;
            airTree.blendParameter = "VerticalSpeed";
            airTree.useAutomaticThresholds = false;
            airTree.AddChild(Clip(clips, "Air_Fall"), -6f);
            airTree.AddChild(Clip(clips, "Air_Apex"), 0f);
            airTree.AddChild(Clip(clips, "Air_Rise"), 5f);

            var land = sm.AddState("Land");
            land.motion = Clip(clips, "Land");
            var dodge = sm.AddState("Dodge");
            dodge.motion = Clip(clips, "Dodge");
            var death = sm.AddState("Death");
            death.motion = Clip(clips, "Death");

            // death first: it wins over every other any-state transition
            var die = Any(sm, death, 0.1f, false);
            die.AddCondition(AnimatorConditionMode.If, 0f, "Dead");

            var toDodge = Any(sm, dodge, 0.04f, false);
            toDodge.AddCondition(AnimatorConditionMode.If, 0f, "Dodge");
            toDodge.AddCondition(AnimatorConditionMode.IfNot, 0f, "Dead");
            ExitToGround(dodge, loco, idle, 0.86f, 0.14f);

            for (var i = 0; i < AttackStates.Length; i++)
            {
                var s = sm.AddState(AttackStates[i]);
                s.motion = Clip(clips, AttackClips[i]);
                s.tag = "Attack";
                var t = Any(sm, s, 0.04f, true);
                t.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
                t.AddCondition(AnimatorConditionMode.Equals, i, "AttackClip");
                t.AddCondition(AnimatorConditionMode.IfNot, 0f, "Dead");
                ExitToGround(s, loco, idle, AttackExit[i], 0.16f);
                // moving again after the strike: blend into the run instead of sliding through the recovery
                var early = Go(s, loco, 0.2f, AttackExit[i] * 0.62f);
                early.AddCondition(AnimatorConditionMode.Greater, 2.2f, "MoveSpeed");
            }

            foreach (var (name, clip, index) in new[] { ("Cast_Fireball", "Cast_Fireball", 0), ("Cast_Heal", "Cast_Heal", 1) })
            {
                var s = sm.AddState(name);
                s.motion = Clip(clips, clip);
                s.tag = "Cast";
                var t = Any(sm, s, 0.05f, false);
                t.AddCondition(AnimatorConditionMode.If, 0f, "Cast");
                t.AddCondition(AnimatorConditionMode.Equals, index, "Spell");
                t.AddCondition(AnimatorConditionMode.IfNot, 0f, "Dead");
                ExitToGround(s, loco, idle, 0.84f, 0.16f);
            }

            Go(idle, loco, 0.1f).AddCondition(AnimatorConditionMode.Greater, 0.15f, "MoveSpeed");
            Go(loco, idle, 0.2f).AddCondition(AnimatorConditionMode.Less, 0.1f, "MoveSpeed");
            foreach (var ground in new[] { idle, loco })
            {
                Go(ground, air, 0.05f).AddCondition(AnimatorConditionMode.If, 0f, "Jump");
                Go(ground, air, 0.12f).AddCondition(AnimatorConditionMode.IfNot, 0f, "Grounded");
            }

            Go(air, land, 0.04f).AddCondition(AnimatorConditionMode.If, 0f, "Grounded");
            ExitToGround(land, loco, idle, 0.62f, 0.16f);
            Go(land, loco, 0.14f, 0.18f).AddCondition(AnimatorConditionMode.Greater, 3.0f, "MoveSpeed");
            Go(land, air, 0.05f).AddCondition(AnimatorConditionMode.If, 0f, "Jump");

            AddHitLayer(ctrl, Clip(clips, "Hit"), "Hit", 0.03f);
            EditorUtility.SetDirty(ctrl);
            Log($"HERO_CONTROLLER {HeroControllerPath} states={string.Join(",", sm.states.Select(s => s.state.name))} " +
                $"params={string.Join(",", ctrl.parameters.Select(p => p.name))} layers={ctrl.layers.Length}");
            return ctrl;
        }

        // ------------------------------------------------------------------ goblin

        public static AnimatorController BuildGoblinController()
        {
            var clips = Clips(GoblinFbx);
            var ctrl = NewController(GoblinControllerPath);
            ctrl.AddParameter(EnemyAnimator.SpeedParam, AnimatorControllerParameterType.Float);
            ctrl.AddParameter(new AnimatorControllerParameter { name = "LocoRate", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
            ctrl.AddParameter(EnemyAnimator.AttackTrigger, AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter(EnemyAnimator.HitTrigger, AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter(EnemyAnimator.DeathTrigger, AnimatorControllerParameterType.Trigger);

            var sm = ctrl.layers[0].stateMachine;
            var idle = sm.AddState("Idle", new Vector3(250, 0));
            idle.motion = Clip(clips, "Idle");
            sm.defaultState = idle;
            var walk = ctrl.CreateBlendTreeInController("Walk", out var tree, 0);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = EnemyAnimator.SpeedParam;
            tree.useAutomaticThresholds = false;
            tree.AddChild(Clip(clips, "Walk"), 0f);
            tree.AddChild(Clip(clips, "Walk"), 1.6f);
            tree.AddChild(Clip(clips, "Run"), 4.2f);
            walk.speedParameterActive = true;
            walk.speedParameter = "LocoRate";
            var attack = sm.AddState("Attack");
            attack.motion = Clip(clips, "Attack");
            var death = sm.AddState("Death");
            death.motion = Clip(clips, "Death");

            Any(sm, death, 0.06f, false).AddCondition(AnimatorConditionMode.If, 0f, EnemyAnimator.DeathTrigger);
            Any(sm, attack, 0.06f, true).AddCondition(AnimatorConditionMode.If, 0f, EnemyAnimator.AttackTrigger);
            Go(attack, idle, 0.12f, 0.93f);
            Go(idle, walk, 0.15f).AddCondition(AnimatorConditionMode.Greater, 0.2f, EnemyAnimator.SpeedParam);
            Go(walk, idle, 0.2f).AddCondition(AnimatorConditionMode.Less, 0.1f, EnemyAnimator.SpeedParam);

            AddHitLayer(ctrl, Clip(clips, "Hit"), EnemyAnimator.HitTrigger, 0.02f);
            EditorUtility.SetDirty(ctrl);
            Log($"GOBLIN_CONTROLLER {GoblinControllerPath} states={string.Join(",", sm.states.Select(s => s.state.name))} layers={ctrl.layers.Length}");
            return ctrl;
        }

        // ------------------------------------------------------------------ timing

        /// <summary>Hit windows = impact frame of each weapon's attack clips (60 fps) to the end of the strike.</summary>
        public static MeleeTimingTable BuildTimingTable()
        {
            var table = AssetDatabase.LoadAssetAtPath<MeleeTimingTable>(TimingPath);
            if (table == null)
            {
                table = ScriptableObject.CreateInstance<MeleeTimingTable>();
                AssetDatabase.CreateAsset(table, TimingPath);
            }

            var entries = new List<MeleeTimingTable.Entry>
            {
                new MeleeTimingTable.Entry { weaponId = CombatIds.Sword, hitWindowStart = 0.15f, hitWindowEnd = 0.26f },
                new MeleeTimingTable.Entry { weaponId = CombatIds.Axe, hitWindowStart = 0.28f, hitWindowEnd = 0.40f },
                // final polish: the staff's damage moment moved from 0.17-0.28 s to 0.30-0.40 s so the bolt released at
                // the casting clip's release frame (~0.15 s) can visibly fly to the target and land as the damage is
                // applied. Inside the same swing (cooldown 0.9 s, attack lock 0.42 s); damage and hit rules unchanged.
                new MeleeTimingTable.Entry { weaponId = CombatIds.Staff, hitWindowStart = 0.30f, hitWindowEnd = 0.40f },
            };
            // item variants (knight sword, hunter axe, rune staff) swing like their base weapon
            foreach (var v in Voxelheim.Player.EditorTools.PlayerContentBuilder.WeaponVariants)
            {
                var b = entries.Find(e => e.weaponId == v.BaseId);
                entries.Add(new MeleeTimingTable.Entry { weaponId = v.ItemId, hitWindowStart = b.hitWindowStart, hitWindowEnd = b.hitWindowEnd });
            }

            table.SetEntries(entries.ToArray());
            EditorUtility.SetDirty(table);
            return table;
        }

        // ------------------------------------------------------------------ fx

        public sealed class FxAssets
        {
            public Material Trail;
            public GameObject Hit;
            public GameObject Heal;
            public GameObject CastFlash;
            public GameObject FireballImpact;
            public FireballProjectile Fireball;
            public CombatFeel.WeaponFeel[] Feel;
            public AudioClip FireballCast;
            public AudioClip HealCast;
            public AudioClip Hurt;
        }

        private static Material Mat(string name, Shader shader, Action<Material> setup)
        {
            var path = $"{MaterialsDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }

            m.shader = shader;
            setup(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        private static AudioClip Sfx(string name)
        {
            var path = $"{SfxDir}/{name}.wav";
            var importer = (AudioImporter)AssetImporter.GetAtPath(path);
            if (importer == null) throw new InvalidOperationException("Missing " + path + " (run Tools/Audio/artdir_sfx.py)");
            var s = importer.defaultSampleSettings;
            s.loadType = AudioClipLoadType.DecompressOnLoad;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = 0.6f;
            importer.defaultSampleSettings = s;
            importer.forceToMono = true;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        }

        private static Gradient Fade(Color a, Color b, float holdAlpha = 0.2f)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(a, 0f), new GradientColorKey(b, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, holdAlpha), new GradientAlphaKey(0f, 1f) });
            return g;
        }

        private struct Ps
        {
            public string Name;
            public int Count;
            public float Delay;
            public Vector2 Life, Speed, Size;
            public Color ColorA, ColorB, EndColor;
            public float Gravity;
            public ParticleSystemShapeType Shape;
            public float Angle, Radius;
            public ParticleSystemRenderMode Mode;
            public Material Material;
            public bool Cubes, Local, Grow;
            public float Stretch, Drag, RateOverTime, Duration;
        }

        private static ParticleSystem AddSystem(Transform parent, Ps p, Mesh cube)
        {
            var go = new GameObject(p.Name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = p.Duration > 0f ? p.Duration : 0.5f;
            main.loop = false;
            main.playOnAwake = false;
            main.startDelay = p.Delay;
            main.startLifetime = new ParticleSystem.MinMaxCurve(p.Life.x, p.Life.y);
            main.startSpeed = new ParticleSystem.MinMaxCurve(p.Speed.x, p.Speed.y);
            main.startSize = new ParticleSystem.MinMaxCurve(p.Size.x, p.Size.y);
            main.startColor = new ParticleSystem.MinMaxGradient(p.ColorA, p.ColorB);
            main.gravityModifier = p.Gravity;
            main.simulationSpace = p.Local ? ParticleSystemSimulationSpace.Local : ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = Mathf.Max(8, p.Count * 2 + (int)(p.RateOverTime * main.duration) + 4);
            if (p.Cubes)
            {
                main.startRotation3D = true;
                main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                var rot = ps.rotationOverLifetime;
                rot.enabled = true;
                rot.separateAxes = true;
                rot.x = new ParticleSystem.MinMaxCurve(-8f, 8f);
                rot.y = new ParticleSystem.MinMaxCurve(-8f, 8f);
                rot.z = new ParticleSystem.MinMaxCurve(-8f, 8f);
            }

            var em = ps.emission;
            em.rateOverTime = p.RateOverTime;
            em.SetBursts(p.Count > 0 ? new[] { new ParticleSystem.Burst(0f, (short)p.Count) } : Array.Empty<ParticleSystem.Burst>());
            var sh = ps.shape;
            sh.enabled = true;
            sh.shapeType = p.Shape;
            sh.angle = p.Angle;
            sh.radius = Mathf.Max(0.001f, p.Radius);
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, p.Grow ? AnimationCurve.EaseInOut(0f, 0.5f, 1f, 1.4f) : new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.6f, 0.8f), new Keyframe(1f, 0f)));
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = new ParticleSystem.MinMaxGradient(Fade(Color.white, p.EndColor == default ? Color.white : p.EndColor, p.Cubes ? 0.8f : 0.15f));
            if (p.Drag > 0f)
            {
                var lim = ps.limitVelocityOverLifetime;
                lim.enabled = true;
                lim.drag = p.Drag;
                lim.multiplyDragByParticleSize = false;
            }

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = p.Material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            if (p.Cubes)
            {
                r.renderMode = ParticleSystemRenderMode.Mesh;
                r.mesh = cube;
                r.alignment = ParticleSystemRenderSpace.Local;
            }
            else
            {
                r.renderMode = p.Mode;
                if (p.Mode == ParticleSystemRenderMode.Stretch)
                {
                    r.lengthScale = 1f;
                    r.velocityScale = p.Stretch;
                }
            }

            return ps;
        }

        private static GameObject SavePrefab(GameObject go, string path)
        {
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path, out var ok);
            Object.DestroyImmediate(go);
            if (!ok) throw new InvalidOperationException("Could not save " + path);
            return prefab;
        }

        public static FxAssets BuildFx()
        {
            System.IO.Directory.CreateDirectory(FxDir);
            AssetDatabase.Refresh();
            var trailShader = Shader.Find("Voxelheim/ArtDirection/WeaponTrail");
            var fxShader = Shader.Find("Voxelheim/ArtDirection/FxParticle");
            if (trailShader == null || fxShader == null) throw new InvalidOperationException("AD fx shaders not compiled");
            var fx = new FxAssets
            {
                Trail = Mat("M_AD_WeaponTrail", trailShader, m => { m.SetFloat("_Intensity", 1.3f); m.SetFloat("_EdgePower", 1.6f); m.renderQueue = 3100; }),
            };
            var glow = Mat("M_AD_FxGlow", fxShader, m =>
            {
                m.SetFloat("_Soft", 1f);
                m.SetFloat("_Intensity", 1.6f);
                m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
                m.SetFloat("_ZWrite", 0f);
                m.renderQueue = 3050;
            });
            var chips = Mat("M_AD_FxChips", fxShader, m =>
            {
                m.SetFloat("_Soft", 0f);
                m.SetFloat("_Intensity", 1f);
                m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
                m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.Zero);
                m.SetFloat("_ZWrite", 1f);
                m.renderQueue = 2450;
            });
            var fireTrailMat = Mat("M_AD_FireballTrail", trailShader, m => { m.SetFloat("_Intensity", 1.6f); m.SetFloat("_EdgePower", 0.3f); m.renderQueue = 3100; });
            var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");

            // -- melee impact: hot flash, a fan of sparks along the swing, chips and a puff of dust
            var hit = new GameObject("FX_AD_Hit");
            AddSystem(hit.transform, new Ps { Name = "Flash", Count = 1, Life = new Vector2(0.06f, 0.06f), Size = new Vector2(0.6f, 0.6f), ColorA = new Color(1f, 0.82f, 0.55f, 0.5f), ColorB = new Color(1f, 0.82f, 0.55f, 0.5f), Shape = ParticleSystemShapeType.Sphere, Radius = 0.01f, Mode = ParticleSystemRenderMode.Billboard, Material = glow, Duration = 0.1f }, cube);
            AddSystem(hit.transform, new Ps { Name = "Sparks", Count = 9, Life = new Vector2(0.12f, 0.24f), Speed = new Vector2(4f, 7.5f), Size = new Vector2(0.04f, 0.07f), ColorA = new Color(1f, 0.85f, 0.45f), ColorB = new Color(1f, 0.97f, 0.8f), EndColor = new Color(1f, 0.5f, 0.2f), Gravity = 1.2f, Shape = ParticleSystemShapeType.Cone, Angle = 38f, Radius = 0.05f, Mode = ParticleSystemRenderMode.Stretch, Stretch = 0.05f, Material = glow, Drag = 3f, Duration = 0.3f }, cube);
            AddSystem(hit.transform, new Ps { Name = "Chips", Count = 6, Life = new Vector2(0.35f, 0.55f), Speed = new Vector2(1.8f, 3.6f), Size = new Vector2(0.05f, 0.09f), ColorA = new Color(0.47f, 0.66f, 0.22f), ColorB = new Color(0.86f, 0.82f, 0.7f), Gravity = 2.6f, Shape = ParticleSystemShapeType.Cone, Angle = 55f, Radius = 0.08f, Material = chips, Cubes = true, Duration = 0.6f }, cube);
            AddSystem(hit.transform, new Ps { Name = "Dust", Count = 4, Life = new Vector2(0.3f, 0.45f), Speed = new Vector2(0.4f, 0.9f), Size = new Vector2(0.25f, 0.4f), ColorA = new Color(0.95f, 0.9f, 0.8f, 0.35f), ColorB = new Color(0.9f, 0.85f, 0.75f, 0.25f), Shape = ParticleSystemShapeType.Sphere, Radius = 0.1f, Mode = ParticleSystemRenderMode.Billboard, Material = glow, Grow = true, Drag = 2f, Duration = 0.5f }, cube);
            fx.Hit = SavePrefab(hit, FxDir + "/FX_AD_Hit.prefab");

            // -- heal: green-gold motes rising around the hero, a ring at the feet
            var heal = new GameObject("FX_AD_Heal");
            AddSystem(heal.transform, new Ps { Name = "Motes", Count = 0, RateOverTime = 46f, Duration = 0.55f, Life = new Vector2(0.6f, 0.95f), Speed = new Vector2(0.9f, 1.7f), Size = new Vector2(0.06f, 0.12f), ColorA = new Color(0.55f, 1f, 0.45f), ColorB = new Color(1f, 0.92f, 0.45f), EndColor = new Color(0.6f, 1f, 0.7f), Gravity = -0.15f, Shape = ParticleSystemShapeType.Cone, Angle = 6f, Radius = 0.55f, Mode = ParticleSystemRenderMode.Billboard, Material = glow, Local = true }, cube);
            var ring = AddSystem(heal.transform, new Ps { Name = "Ring", Count = 1, Life = new Vector2(0.45f, 0.45f), Size = new Vector2(1.9f, 1.9f), ColorA = new Color(0.5f, 1f, 0.5f, 0.55f), ColorB = new Color(0.5f, 1f, 0.5f, 0.55f), Shape = ParticleSystemShapeType.Sphere, Radius = 0.01f, Mode = ParticleSystemRenderMode.HorizontalBillboard, Material = glow, Local = true, Grow = true, Duration = 0.5f }, cube);
            ring.transform.localPosition = new Vector3(0f, 0.06f, 0f);
            foreach (var ps in heal.GetComponentsInChildren<ParticleSystem>()) ps.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f) * Quaternion.identity;
            ring.transform.localRotation = Quaternion.identity;
            fx.Heal = SavePrefab(heal, FxDir + "/FX_AD_Heal.prefab");

            // -- fireball release at the palm
            var flash = new GameObject("FX_AD_CastFlash");
            AddSystem(flash.transform, new Ps { Name = "Flash", Count = 1, Life = new Vector2(0.1f, 0.1f), Size = new Vector2(0.8f, 0.8f), ColorA = new Color(1f, 0.6f, 0.2f, 0.9f), ColorB = new Color(1f, 0.75f, 0.3f, 0.9f), Shape = ParticleSystemShapeType.Sphere, Radius = 0.01f, Mode = ParticleSystemRenderMode.Billboard, Material = glow, Duration = 0.12f }, cube);
            AddSystem(flash.transform, new Ps { Name = "Embers", Count = 8, Life = new Vector2(0.18f, 0.32f), Speed = new Vector2(2f, 4.5f), Size = new Vector2(0.04f, 0.08f), ColorA = new Color(1f, 0.55f, 0.15f), ColorB = new Color(1f, 0.85f, 0.4f), EndColor = new Color(0.8f, 0.2f, 0.05f), Gravity = -0.3f, Shape = ParticleSystemShapeType.Cone, Angle = 30f, Radius = 0.05f, Mode = ParticleSystemRenderMode.Stretch, Stretch = 0.04f, Material = glow, Drag = 2.5f, Duration = 0.35f }, cube);
            fx.CastFlash = SavePrefab(flash, FxDir + "/FX_AD_CastFlash.prefab");

            // -- fireball impact: burst, embers, dark smoke chips
            var boom = new GameObject("FX_AD_FireballImpact");
            AddSystem(boom.transform, new Ps { Name = "Flash", Count = 1, Life = new Vector2(0.12f, 0.12f), Size = new Vector2(1.5f, 1.5f), ColorA = new Color(1f, 0.6f, 0.2f, 0.95f), ColorB = new Color(1f, 0.7f, 0.3f, 0.95f), Shape = ParticleSystemShapeType.Sphere, Radius = 0.01f, Mode = ParticleSystemRenderMode.Billboard, Material = glow, Grow = true, Duration = 0.15f }, cube);
            AddSystem(boom.transform, new Ps { Name = "Embers", Count = 16, Life = new Vector2(0.25f, 0.5f), Speed = new Vector2(2.5f, 6f), Size = new Vector2(0.05f, 0.1f), ColorA = new Color(1f, 0.5f, 0.12f), ColorB = new Color(1f, 0.85f, 0.4f), EndColor = new Color(0.7f, 0.15f, 0.05f), Gravity = 1.5f, Shape = ParticleSystemShapeType.Sphere, Radius = 0.15f, Mode = ParticleSystemRenderMode.Stretch, Stretch = 0.05f, Material = glow, Drag = 2f, Duration = 0.5f }, cube);
            AddSystem(boom.transform, new Ps { Name = "Smoke", Count = 6, Life = new Vector2(0.5f, 0.8f), Speed = new Vector2(0.8f, 1.8f), Size = new Vector2(0.1f, 0.16f), ColorA = new Color(0.25f, 0.22f, 0.2f), ColorB = new Color(0.4f, 0.36f, 0.32f), Gravity = -0.4f, Shape = ParticleSystemShapeType.Sphere, Radius = 0.2f, Material = chips, Cubes = true, Drag = 1.5f, Duration = 0.8f }, cube);
            fx.FireballImpact = SavePrefab(boom, FxDir + "/FX_AD_FireballImpact.prefab");

            fx.Fireball = BuildFireball(fireTrailMat, glow, cube, fx.FireballImpact, Sfx("SFX_Fireball_Impact"));
            fx.Feel = new[]
            {
                new CombatFeel.WeaponFeel { weaponId = CombatIds.Sword, trailColor = new Color(0.85f, 0.93f, 1f, 0.85f), trailLead = 0.07f, trailDuration = 0.13f, hitstop = 0.05f, shake = 0.022f, swing = Sfx("SFX_Swing_Sword"), impact = Sfx("SFX_Hit_Sword"), impactVolume = 0.8f },
                new CombatFeel.WeaponFeel { weaponId = CombatIds.Axe, trailColor = new Color(1f, 0.86f, 0.66f, 0.85f), trailLead = 0.11f, trailDuration = 0.17f, hitstop = 0.09f, shake = 0.05f, swing = Sfx("SFX_Swing_Axe"), impact = Sfx("SFX_Hit_Axe"), impactVolume = 0.95f },
                new CombatFeel.WeaponFeel { weaponId = CombatIds.Staff, trailColor = new Color(0.72f, 0.85f, 1f, 0.75f), trailLead = 0.08f, trailDuration = 0.14f, hitstop = 0.06f, shake = 0.03f, swing = Sfx("SFX_Swing_Staff"), impact = Sfx("SFX_Hit_Staff"), impactVolume = 0.8f },
            };
            // item variants feel like their base weapon (same sounds, trail and hitstop)
            fx.Feel = fx.Feel.Concat(Voxelheim.Player.EditorTools.PlayerContentBuilder.WeaponVariants.Select(v =>
            {
                var f = fx.Feel.First(b => b.weaponId == v.BaseId);
                f.weaponId = v.ItemId;
                return f;
            })).ToArray();
            fx.FireballCast = Sfx("SFX_Fireball_Cast");
            fx.HealCast = Sfx("SFX_Heal_Cast");
            fx.Hurt = Sfx("SFX_Hero_Hurt");
            Log($"FX trail={fx.Trail.name} hit={fx.Hit.name} heal={fx.Heal.name} fireball={FireballVariantPath}");
            return fx;
        }

        /// <summary>Variant of the game's Fireball with an ember trail, flickering core and an impact puff.</summary>
        private static FireballProjectile BuildFireball(Material trailMat, Material glow, Mesh cube, GameObject impact, AudioClip impactSound)
        {
            var root = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(GameFireball));
            try
            {
                var trail = root.AddComponent<TrailRenderer>();
                trail.sharedMaterial = trailMat;
                trail.time = 0.2f;
                trail.minVertexDistance = 0.05f;
                trail.widthCurve = new AnimationCurve(new Keyframe(0f, 0.36f), new Keyframe(1f, 0f));
                trail.colorGradient = Fade(new Color(1f, 0.75f, 0.3f, 0.9f), new Color(1f, 0.3f, 0.05f, 0f), 0.05f);
                trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                trail.receiveShadows = false;
                trail.textureMode = LineTextureMode.Stretch;
                trail.alignment = LineAlignment.View;
                var embers = AddSystem(root.transform, new Ps { Name = "Embers", Count = 0, RateOverTime = 70f, Duration = 3f, Life = new Vector2(0.2f, 0.4f), Speed = new Vector2(0.2f, 0.8f), Size = new Vector2(0.05f, 0.11f), ColorA = new Color(1f, 0.55f, 0.15f), ColorB = new Color(1f, 0.85f, 0.4f), EndColor = new Color(0.6f, 0.15f, 0.05f), Gravity = -0.4f, Shape = ParticleSystemShapeType.Sphere, Radius = 0.12f, Mode = ParticleSystemRenderMode.Billboard, Material = glow }, cube);
                var main = embers.main;
                main.loop = true;
                var fx = root.AddComponent<FireballFx>();
                fx.Configure(trail, embers, root.transform.Find("Core"), impact, impactSound);
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, FireballVariantPath, out var ok);
                if (!ok) throw new InvalidOperationException("Could not save " + FireballVariantPath);
                return prefab.GetComponent<FireballProjectile>();
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        // ------------------------------------------------------------------ prefab wiring

        private static void Set(Object target, string property, Object value)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(property) ?? throw new InvalidOperationException($"{target.GetType().Name}.{property} not found");
            p.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Adds the polish components to the hero variant being built (root = prefab instance).</summary>
        public static void WireHero(GameObject root, GameObject model, Transform socket, FxAssets fx, MeleeTimingTable timing)
        {
            // the model hangs under a pivot that leans / banks / lags (its origin stays at the feet)
            var pivot = new GameObject("ModelPivot").transform;
            pivot.SetParent(root.transform, false);
            model.transform.SetParent(pivot, false);
            var animator = model.GetComponent<Animator>();
            var polish = root.AddComponent<HeroAnimationPolish>();
            polish.Configure(animator, pivot, PlayerContentBuilderFind(model.transform, "Cape1"), PlayerContentBuilderFind(model.transform, "Cape2"));
            var trail = root.AddComponent<WeaponTrail>();
            trail.Setup(fx.Trail);
            var feel = root.AddComponent<CombatFeel>();
            feel.Configure(animator, root.GetComponent<WeaponAttachment>(), trail, fx.Feel, fx.Hit, fx.Heal, fx.CastFlash,
                PlayerContentBuilderFind(model.transform, "Hand.L"), fx.FireballCast, fx.HealCast, fx.Hurt);
            Set(root.GetComponent<MeleeAttacker>(), "timing", timing);
            Set(root.GetComponent<SpellCaster>(), "projectilePrefab", fx.Fireball);
            // softer damage flash: a short warm tint instead of the near-white 55 % wash
            var flash = new SerializedObject(root.GetComponent<HitFlash>());
            flash.FindProperty("flashColor").colorValue = new Color(1f, 0.6f, 0.5f, 0.42f);
            flash.FindProperty("duration").floatValue = 0.08f;
            flash.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void WireGoblin(GameObject root, GameObject model)
        {
            var polish = root.AddComponent<EnemyAnimationPolish>();
            polish.Configure(model.transform);
        }

        private static Transform PlayerContentBuilderFind(Transform t, string name) =>
            Voxelheim.Player.EditorTools.PlayerContentBuilder.FindDeep(t, name) ?? throw new InvalidOperationException(name + " not found under " + t.name);
    }
}

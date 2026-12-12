using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using Voxelheim.Combat;
using Voxelheim.Core;
using Voxelheim.Enemies.Encounters;
using Voxelheim.Integration.EditorTools;
using Voxelheim.Items;
using Voxelheim.Persistence;
using Voxelheim.Player;
using Voxelheim.Progression;
using Voxelheim.Services;
using Voxelheim.UI;
using Voxelheim.World;
using Object = UnityEngine.Object;

namespace Voxelheim.Game.EditModeTests
{
    /// <summary>
    /// Opens the release scene Game.unity as it is on disk and checks the integration wiring (PHASE_A_HANDOFF.md),
    /// the single instances, the absence of stubs/debug helpers, the prefab instances and Build Settings.
    /// </summary>
    public class GameSceneWiringTests
    {
        private Scene _scene;

        [OneTimeSetUp]
        public void OpenScene()
        {
            Assert.IsTrue(File.Exists(GameSceneBuilder.GameScenePath), "Game.unity exists (built by GameSceneBuilder)");
            _scene = EditorSceneManager.OpenScene(GameSceneBuilder.GameScenePath, OpenSceneMode.Single);
        }

        [OneTimeTearDown]
        public void CloseScene() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        private T One<T>() where T : Component
        {
            var all = GameSceneBuilder.All<T>(_scene).ToList();
            Assert.AreEqual(1, all.Count, $"exactly one {typeof(T).Name} in Game.unity");
            return all[0];
        }

        private static Object Ref(Object owner, string property)
        {
            var p = new SerializedObject(owner).FindProperty(property);
            Assert.IsNotNull(p, $"{owner.GetType().Name}.{property} exists");
            return p.objectReferenceValue;
        }

        [Test]
        public void Build_settings_start_with_Game_and_contain_the_floor_scene()
        {
            var scenes = EditorBuildSettings.scenes;
            Assert.GreaterOrEqual(scenes.Length, 2);
            Assert.AreEqual(GameSceneBuilder.GameScenePath, scenes[0].path);
            Assert.IsTrue(scenes[0].enabled);
            foreach (var floor in GameSceneBuilder.FloorScenePaths)
                Assert.IsTrue(scenes.Any(s => s.enabled && s.path == floor), floor + " in Build Settings");
            Assert.AreEqual(3, GameSceneBuilder.FloorScenePaths.Length, "three dungeon floors");
            Assert.IsEmpty(GameSceneBuilder.VerifyBuildSettings(_scene), "FloorTravel floors are loadable by name in a player");
        }

        [Test]
        public void Builder_verification_finds_no_problem()
        {
            Assert.IsEmpty(GameSceneBuilder.Verify(_scene, false));
        }

        [Test]
        public void Player_hero_camera_and_mobile_controls_are_wired_like_PlayerTest()
        {
            var vitals = One<PlayerVitals>();
            var progression = One<ProgressionService>();
            var inventory = One<InventoryComponent>();
            var formula = AssetDatabase.LoadAssetAtPath<Object>(GameSceneBuilder.DamageFormulaPath);
            var orbit = One<ThirdPersonCamera>();
            var hero = vitals.gameObject;

            Assert.IsTrue(PrefabUtility.IsPartOfPrefabInstance(hero), "PlayerHero is a connected prefab instance");
            Assert.AreEqual(GameSceneBuilder.HeroPrefabPath, PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(hero));
            Assert.AreEqual(GameSceneBuilder.CameraPrefabPath, PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(orbit.gameObject));
            Assert.AreEqual(GameSceneBuilder.MobilePrefabPath, PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(One<MobileControlLabels>().gameObject));
            Assert.AreEqual(GameSceneBuilder.GameUIPrefabPath, PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(One<GameUIController>().gameObject));

            Assert.AreSame(progression, Ref(vitals, "statsProvider.target"));
            Assert.AreSame(formula, Ref(vitals, "damageFormula.target"));
            Assert.AreSame(inventory, Ref(hero.GetComponent<MeleeAttacker>(), "inventory.target"));
            Assert.AreSame(formula, Ref(hero.GetComponent<MeleeAttacker>(), "damageFormula.target"));
            Assert.AreSame(formula, Ref(hero.GetComponent<SpellCaster>(), "damageFormula.target"));
            Assert.AreSame(inventory, Ref(hero.GetComponent<PotionUser>(), "inventory.target"));
            Assert.AreSame(inventory, Ref(hero.GetComponent<CombatSlots>(), "inventory.target"));
            Assert.AreSame(hero.GetComponent<MeleeAttacker>(), Ref(hero.GetComponent<CombatSlots>(), "melee"));
            Assert.AreSame(hero.GetComponent<SpellCaster>(), Ref(hero.GetComponent<CombatSlots>(), "caster"));
            Assert.IsTrue(hero.GetComponentsInChildren<Transform>(true).Any(t => t.name == "ModelAD" && t.gameObject.activeInHierarchy), "Art Direction v2 hero model");
            Assert.AreSame(inventory, Ref(hero.GetComponent<WeaponAttachment>(), "inventory.target"));
            Assert.AreSame(progression, Ref(hero.GetComponent<HeroAppearance>(), "statsProvider.target"));
            Assert.AreSame(orbit.transform, Ref(hero.GetComponent<PlayerMotor>(), "cameraTransform"));
            Assert.AreSame(orbit, Ref(hero.GetComponent<PlayerController>(), "cameraRig"));
            Assert.AreSame(hero.transform, Ref(orbit, "target"));
            Assert.AreSame(One<TouchLookArea>(), Ref(orbit, "touchLookArea"));
            Assert.AreSame(One<LocalizationProvider>(), Ref(One<MobileControlLabels>(), "languageSource.target"));
            Assert.AreSame(One<InteractionFocus>(), Ref(One<InteractButtonVisibility>(), "focus.target"));

            var start = GameSceneBuilder.All<SpawnPoint>(_scene).Single(s => s.Id == WorldIds.SpawnVillageStart);
            Assert.Less(Vector3.Distance(start.transform.position, hero.transform.position), 0.01f, "hero at spawn.village_start");
        }

        [Test]
        public void UI_death_and_save_coordinators_are_wired()
        {
            var ui = One<GameUIController>();
            var death = One<DeathCoordinatorBehaviour>();
            var save = One<SaveCoordinatorBehaviour>();
            var vitals = One<PlayerVitals>();
            var world = One<WorldProgress>();
            var inventory = One<InventoryComponent>();

            Assert.AreSame(ui.gameObject, death.gameObject, "DeathCoordinatorBehaviour sits on the GameUI root");
            Assert.AreSame(inventory, Ref(ui, "inventory.target"));
            Assert.AreSame(vitals, Ref(ui, "player.target"));
            Assert.AreSame(One<ProgressionService>(), Ref(ui, "progression.target"));
            Assert.AreSame(world, Ref(ui, "world.target"));
            Assert.AreSame(world, Ref(ui, "factionChoice.target"));
            Assert.AreSame(vitals.GetComponent<PotionUser>(), Ref(ui, "consumableUser.target"));
            Assert.AreSame(vitals.GetComponent<CombatSlots>(), Ref(ui, "combatSlots.target"), "HUD / inventory slot UI reads the hero's combat slots");
            Assert.AreSame(save, Ref(ui, "saveCoordinator"));
            Assert.AreSame(One<LocalizationProvider>(), Ref(ui, "localization"));
            Assert.AreSame(One<GameSettingsService>(), Ref(ui, "settings"));

            Assert.AreSame(vitals, Ref(death, "player.target"));
            Assert.AreSame(inventory, Ref(death, "inventory.target"));
            Assert.AreSame(world, Ref(death, "world.target"));
            Assert.AreSame(save, Ref(death, "saveCoordinator"));

            Assert.AreSame(vitals, Ref(save, "player.target"));
            Assert.AreSame(world, Ref(save, "world.target"));
        }

        [Test]
        public void Every_save_participant_is_registered_exactly_once()
        {
            var save = One<SaveCoordinatorBehaviour>();
            var list = new SerializedObject(save).FindProperty("participants");
            var listed = new List<Object>();
            for (var i = 0; i < list.arraySize; i++) listed.Add(list.GetArrayElementAtIndex(i).FindPropertyRelative("target").objectReferenceValue);

            var expected = new Object[]
            {
                One<ProgressionService>(), One<EncounterManager>(), One<InventoryComponent>(), One<WorldProgress>(), One<PlayerVitals>(),
                One<CombatSlots>(),
            };
            Assert.AreEqual(expected.Length, listed.Count);
            foreach (var e in expected) Assert.AreEqual(1, listed.Count(o => o == e), e.GetType().Name + " listed once");

            var participants = GameSceneBuilder.All<MonoBehaviour>(_scene).OfType<ISaveParticipant>().Cast<Object>().ToList();
            CollectionAssert.AreEquivalent(participants, listed, "every ISaveParticipant of the scene is registered");
        }

        [Test]
        public void World_and_enemy_systems_use_the_real_services()
        {
            var world = One<WorldProgress>();
            var encounters = One<EncounterManager>();
            var progression = One<ProgressionService>();
            var vitals = One<PlayerVitals>();

            Assert.AreSame(One<InventoryComponent>(), Ref(world, "inventory.target"));
            Assert.AreSame(progression, Ref(world, "progression.target"));
            Assert.AreSame(encounters, Ref(world, "encounters.target"));
            Assert.AreSame(vitals, Ref(world, "player.target"));
            Assert.AreSame(One<LocalizationProvider>(), Ref(world, "languageSource.target"));
            Assert.AreSame(One<FloorTravel>(), Ref(world, "floorTravel"));
            Assert.AreSame(world, Ref(progression, "factionState.target"));
            Assert.AreSame(progression, Ref(encounters, "progression.target"));
            Assert.AreSame(vitals, Ref(encounters, "player.target"));
            Assert.AreSame(AssetDatabase.LoadAssetAtPath<Object>(GameSceneBuilder.DamageFormulaPath), Ref(encounters, "damageFormula.target"));

            var zones = GameSceneBuilder.All<EnemySpawnZone>(_scene).ToList();
            Assert.IsNotEmpty(zones);
            foreach (var zone in zones) Assert.AreSame(encounters, Ref(zone, "encounters.target"), zone.name);

            var npcs = GameSceneBuilder.All<NpcInteractable>(_scene).ToList();
            Assert.AreSame(One<GameUIController>(), Ref(npcs.Single(n => n.NpcId == WorldIds.Blacksmith), "vendorScreen.target"));
            Assert.IsNull(Ref(npcs.Single(n => n.NpcId == WorldIds.Elder), "vendorScreen.target"));

            foreach (var b in GameSceneBuilder.All<MonoBehaviour>(_scene).Where(b => b is Interactable || b is NpcIdle || b is InteractionFocus))
            {
                Assert.AreSame(vitals, Ref(b, "player.target"), $"{b.name}.{b.GetType().Name}.player");
            }
        }

        [Test]
        public void Things_that_must_be_single_exist_once()
        {
            var all = GameSceneBuilder.All<Component>(_scene).Where(c => c != null).ToList();
            Assert.AreEqual(1, all.OfType<ILanguageSource>().Count(), "one ILanguageSource");
            Assert.AreEqual(1, all.OfType<IPlayerCharacter>().Count(), "one IPlayerCharacter");
            Assert.AreEqual(1, all.OfType<DeathCoordinatorBehaviour>().Count(), "one DeathCoordinatorBehaviour");
            Assert.AreEqual(1, all.OfType<SaveCoordinatorBehaviour>().Count(), "one SaveCoordinatorBehaviour");
            Assert.AreEqual(1, all.OfType<Camera>().Count(), "one camera");
            Assert.AreEqual(1, all.OfType<AudioListener>().Count(), "one AudioListener");
            Assert.AreEqual(1, all.OfType<EventSystem>().Count(), "one EventSystem");
            Assert.AreEqual(1, all.OfType<IInteractionFocus>().Count(), "one IInteractionFocus");
            Assert.AreEqual(1, all.OfType<IVendorScreen>().Count(), "one IVendorScreen");
        }

        [Test]
        public void No_stub_test_or_debug_component_and_no_missing_script()
        {
            var found = new List<string>();
            foreach (var go in GameSceneBuilder.AllGameObjects(_scene))
            {
                if (GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go) > 0) found.Add("missing script on " + GameSceneBuilder.PathOf(go.transform));
                foreach (var b in go.GetComponents<MonoBehaviour>())
                {
                    if (b == null) continue;
                    var type = b.GetType();
                    if (GameSceneBuilder.IsTestOrDebugType(type)) found.Add($"{type.FullName} on {GameSceneBuilder.PathOf(go.transform)}");
                }

                if (go.name.StartsWith("Stub")) found.Add("stub object " + GameSceneBuilder.PathOf(go.transform));
            }

            Assert.IsEmpty(found);
            Assert.IsFalse(GameSceneBuilder.All<Transform>(_scene).Any(t => t.name == GameSceneBuilder.StubGroupName), "no stub group");
        }

        [Test]
        public void The_World_test_scene_itself_was_not_changed()
        {
            // The source keeps its stubs (it is World's test scene); Game.unity is a copy without them.
            var text = File.ReadAllText(GameSceneBuilder.SourceScenePath);
            StringAssert.Contains(GameSceneBuilder.StubGroupName, text);
            StringAssert.DoesNotContain(GameSceneBuilder.StubGroupName, File.ReadAllText(GameSceneBuilder.GameScenePath));
        }
    }
}

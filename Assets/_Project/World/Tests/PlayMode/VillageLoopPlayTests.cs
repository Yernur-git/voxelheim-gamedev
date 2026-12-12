#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Voxelheim.Core;
using Voxelheim.Dungeons;
using Voxelheim.World.Testing;
using Object = UnityEngine.Object;

namespace Voxelheim.World.PlayModeTests
{
    /// <summary>
    /// Smoke test of the real Overworld_Village scene with its stubs: quest → rewards → faction (IFactionChoice) →
    /// blacksmith trade (IVendorScreen) through the InteractionFocus → ruins entrance → additive floor 1 (Teleport, HP/MP
    /// kept) → partial run, leave, re-enter with new encounter IDs → gate → FloorCleared → back to the overworld →
    /// respawn at the checkpoint → load while inside a floor → death inside a floor. Interact() is called directly or
    /// through InteractionFocus.TryInteract (the method behind one Player/Interact press).
    /// </summary>
    public class VillageLoopPlayTests
    {
        private const string Scene = "Assets/_Project/World/Scenes/Overworld_Village.unity";

        private static IEnumerator WaitUntil(Func<bool> condition, float timeout, string what)
        {
            var end = Time.realtimeSinceStartup + timeout;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > end) Assert.Fail("Timed out waiting for " + what);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator Village_quest_to_ruins_floor_1_and_back()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(Scene, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;

            var world = Object.FindAnyObjectByType<WorldProgress>();
            var travel = Object.FindAnyObjectByType<FloorTravel>();
            var inventory = Object.FindAnyObjectByType<StubInventory>();
            var progression = Object.FindAnyObjectByType<StubProgression>();
            var enemies = Object.FindAnyObjectByType<StubEnemyEncounters>();
            var player = Object.FindAnyObjectByType<StubPlayerCharacter>();
            var npcs = Object.FindObjectsByType<NpcInteractable>();
            var elder = npcs.First(n => n.NpcId == WorldIds.Elder);
            var entrance = Object.FindAnyObjectByType<DungeonEntrance>();
            var smith = npcs.First(n => n.NpcId == WorldIds.Blacksmith);
            var ranger = npcs.First(n => n.NpcId == WorldIds.Ranger);
            var scout = npcs.First(n => n.NpcId == WorldIds.Scout);
            var focus = Object.FindAnyObjectByType<InteractionFocus>();
            var vendor = Object.FindAnyObjectByType<StubVendorScreen>();
            var zone = Object.FindObjectsByType<EnemySpawnZone>().Single(z => z.SpawnId == WorldIds.SpawnForestEdge); // stage 4 adds the east quarry zone
            var woodNodes = Object.FindObjectsByType<ResourceNode>().Where(n => n.Logic.ItemId == WorldIds.Wood).ToArray();
            Assert.IsNotNull(world);
            Assert.IsNotNull(focus, "InteractionFocus wired in the scene");
            Assert.IsNotNull(vendor, "StubVendorScreen wired in the scene");
            Assert.AreEqual(3, woodNodes.Length);

            // W6: World labels use the shared Noto Sans (runtime prompt label and the NPC name label baked in the scene).
            Assert.IsNotNull(world.LabelFont);
            Assert.AreEqual("NotoSans-Regular", world.LabelFont.name);
            Assert.AreEqual("NotoSans-Regular", elder.transform.Find("Label").GetComponent<WorldLabel>().FontName);
            Assert.AreEqual("NotoSans-Regular", elder.transform.Find("NameLabel").GetComponent<WorldLabel>().FontName);

            // A3: with UI & Services' language source wired, the NPC name and the prompt follow the game language.
            var nameLabel = elder.transform.Find("NameLabel").GetComponent<WorldLabel>();
            var promptLabel = elder.transform.Find("Label").GetComponent<WorldLabel>();
            var language = world.gameObject.AddComponent<StubLanguageSource>();
            world.SetLanguageSource(language);
            Assert.AreEqual("Elder", nameLabel.CurrentText);
            Assert.IsTrue(language.SetLanguage(LanguageCodes.Kazakh));
            Assert.AreEqual("Ақсақал", nameLabel.CurrentText);
            StringAssert.EndsWith("Сөйлесу", promptLabel.CurrentText);
            Assert.IsTrue(language.SetLanguage(LanguageCodes.English));
            Assert.AreEqual("Elder", nameLabel.CurrentText);
            StringAssert.EndsWith("Talk", promptLabel.CurrentText);

            // Sealed ruins before the quest.
            entrance.Interact();
            Assert.IsFalse(travel.IsInFloor || travel.IsBusy);

            elder.Interact();
            Assert.AreEqual(WorldIds.MainQuest + ".obj.gather_wood", world.CurrentObjective.TextKey);

            // The elder's line above his head follows a language change while it is shown.
            var spokenEn = elder.ShownText;
            Assert.Greater(spokenEn.Length, 12, "the elder's line is shown above him");
            Assert.IsTrue(language.SetLanguage(LanguageCodes.Kazakh));
            var spokenKk = elder.ShownText;
            Assert.Greater(spokenKk.Length, 12);
            Assert.AreNotEqual(spokenEn, spokenKk, "the shown line switches to Kazakh");
            Assert.IsTrue(language.SetLanguage(LanguageCodes.English));
            Assert.AreEqual(spokenEn, elder.ShownText, "and back to English");
            woodNodes[0].Interact();
            woodNodes[0].Interact();
            woodNodes[0].Interact(); // depleted: refused
            woodNodes[1].Interact();
            Assert.AreEqual(3, inventory.GetCount(WorldIds.Wood));
            Assert.IsFalse(woodNodes[0].Logic.IsAvailable);

            // The forest-edge zone asks the encounter stub for goblins (cap 3).
            // IDs "spawn.forest_edge#<n>" with n from the saved world sequence.
            yield return WaitUntil(() => enemies.ActiveCount >= 3 && zone.ActiveCount >= 3, 10f, "3 goblins from spawn.forest_edge");
            var goblins = zone.ActiveEncounterIds.ToArray();
            foreach (var id in goblins)
            {
                Assert.IsTrue(EncounterIds.TryParse(id, out var baseId, out var seq), id);
                Assert.AreEqual(WorldIds.SpawnForestEdge, baseId);
                Assert.Less(seq, world.State.NextEncounterSequence);
                Assert.IsTrue(enemies.DebugDefeat(id));
            }

            Assert.AreEqual(WorldIds.MainQuest + ".obj.return_elder", world.CurrentObjective.TextKey);

            IFactionChoice choice = world;
            var requests = 0;
            choice.FactionChoiceRequested += () => requests++;
            elder.Interact();
            Assert.IsTrue(choice.IsAwaitingFactionChoice);
            Assert.AreEqual(1, requests, "the elder offers the faction choice once");
            Assert.IsTrue(choice.TryChooseFaction(WorldIds.Wildborn)); // what UI & Services' faction dialogue calls
            Assert.IsFalse(choice.TryChooseFaction(WorldIds.IronOrder));
            Assert.AreEqual(WorldIds.Wildborn, world.FactionId);
            Assert.AreEqual(100, progression.TotalXpGranted);
            Assert.AreEqual(50, inventory.Gold);

            // Stage 4 story: the ruins stay sealed until the faction quest is done and the scout has been heard.
            Assert.IsFalse(world.State.IsRuinsUnlocked);
            entrance.Interact();
            Assert.IsFalse(travel.IsInFloor || travel.IsBusy, "sealed until the scout opens the ruins");
            ranger.Interact();
            Assert.AreEqual(WorldIds.WildQuest + ".obj.defeat_raiders", world.CurrentObjective.TextKey);
            for (var i = 1; i <= 3; i++) enemies.DebugRaiseDefeated("spawn.forest_edge#" + (900 + i), WorldIds.GoblinRaider);
            var freshWood = woodNodes.Where(n => n.Logic.IsAvailable).OrderByDescending(n => n.Logic.Charges).First();
            freshWood.Interact();
            freshWood.Interact();
            Assert.AreEqual(WorldIds.WildQuest + ".obj.return_ranger", world.CurrentObjective.TextKey);
            ranger.Interact();
            Assert.AreEqual(1, inventory.GetCount(WorldIds.HunterAxe), "Wildborn reward: the hunter's axe");
            Assert.AreEqual(110, inventory.Gold);
            Assert.AreEqual(220, progression.TotalXpGranted);
            Assert.AreEqual(WorldIds.RuinsQuest + ".obj.talk_scout", world.CurrentObjective.TextKey);
            Assert.IsFalse(world.State.IsRuinsUnlocked);
            scout.Interact();
            Assert.IsTrue(world.State.IsRuinsUnlocked);
            Assert.AreEqual(WorldIds.RuinsQuest + ".obj.clear_ruins_1", world.CurrentObjective.TextKey);

            // W4 + W5: stand next to the blacksmith; the focus picks him and one press opens the vendor screen once.
            player.Teleport(smith.transform.position + smith.transform.forward * 1.5f, smith.transform.rotation);
            yield return WaitUntil(() => ReferenceEquals(focus.Current, smith), 2f, "focus on the blacksmith");
            Assert.IsTrue(focus.TryInteract());
            Assert.IsTrue(vendor.IsVendorOpen);
            Assert.AreEqual(WorldIds.Blacksmith, vendor.OpenVendorId);
            CollectionAssert.AreEqual(new[] { "npc.blacksmith -> opened" }, vendor.CallLog);
            vendor.Close();

            // W1: floor travel uses IPlayerCharacter.Teleport and keeps HP/MP.
            player.DebugSetVitals(60f, 30f);
            var teleports = player.TeleportCount;

            // Enter floor 1 (additive scene load + teleport).
            entrance.Interact();
            yield return WaitUntil(() => travel.IsInFloor, 10f, "floor 1 to load");
            var floor = Object.FindAnyObjectByType<DungeonFloor>();
            Assert.AreEqual(teleports + 1, player.TeleportCount);
            Assert.AreEqual(60f, player.Vitals.Health);
            Assert.AreEqual(30f, player.Vitals.Mana);
            Assert.AreEqual(WorldIds.Floor1, world.CurrentFloorId);
            Assert.AreEqual(2, SceneManager.sceneCount);
            Assert.IsNull(Object.FindAnyObjectByType<StandaloneTestRig>(), "the standalone rig removes itself when loaded additively");
            Assert.Less(Vector3.Distance(player.Root.position, floor.EntryPose.position), 0.5f);
            Assert.IsFalse(GameObject.Find("Environment"), "overworld environment is disabled inside the floor");
            Assert.AreEqual(WorldIds.CheckpointRuinsEntrance, world.State.RespawnPointId);
            var run1 = floor.RequiredEncounterIds.ToArray();
            Assert.AreEqual(4, run1.Length, "floor 1: two raiders and two skeleton guards");
            foreach (var slot in new[] { "raider_1", "raider_2", "guard_1", "guard_2" }) Assert.IsTrue(enemies.IsActive(floor.EncounterIdFor(slot)), slot);
            StringAssert.EndsWith("#" + floor.RunSequence, run1[0]);

            // Partial run: defeat one guard, leave, come back. The second entry activates 4 enemies with new IDs.
            Assert.IsTrue(enemies.DebugDefeat(floor.EncounterIdFor("guard_1")));
            travel.ExitFloor(teleportPlayer: true);
            yield return WaitUntil(() => SceneManager.sceneCount == 1, 10f, "floor scene to unload (partial run)");
            Assert.AreEqual(teleports + 2, player.TeleportCount);
            Assert.IsFalse(world.State.IsFloorCleared(WorldIds.Floor1));
            yield return null;
            entrance.Interact();
            yield return WaitUntil(() => travel.IsInFloor, 10f, "floor 1 to load again");
            floor = Object.FindAnyObjectByType<DungeonFloor>();
            var run2 = floor.RequiredEncounterIds.ToArray();
            Assert.AreEqual(4, run2.Length);
            CollectionAssert.IsEmpty(run2.Intersect(run1), "second entry uses new encounter IDs");
            foreach (var id in run2) Assert.IsTrue(enemies.IsActive(id), id);
            Assert.AreEqual(60f, player.Vitals.Health);
            Assert.AreEqual(30f, player.Vitals.Mana);

            enemies.DebugDefeat(floor.EncounterIdFor("guard_1"));
            enemies.DebugRaiseDefeated(floor.EncounterIdFor("guard_1"), WorldIds.SkeletonGuard);
            enemies.DebugDefeat(floor.EncounterIdFor("guard_2"));
            enemies.DebugDefeat(floor.EncounterIdFor("raider_1"));
            Assert.IsFalse(floor.IsGateOpen);
            enemies.DebugDefeat(floor.EncounterIdFor("raider_2"));
            Assert.IsTrue(floor.IsGateOpen);
            Assert.AreEqual(1, inventory.GetCount(WorldIds.ManaPotion), "floor 1 first-clear reward");
            Assert.IsTrue(world.State.IsFloorCleared(WorldIds.Floor1));
            Assert.AreEqual(WorldIds.RuinsQuest + ".obj.clear_ruins_2", world.CurrentObjective.TextKey);
            yield return new WaitForSeconds(1.7f); // gate animation
            Assert.Less(floor.transform.Find("Gate").localPosition.y, -3f, "gate sank into the floor");

            // Leave through the exit stairs logic, then die and respawn at the checkpoint.
            travel.ExitFloor(teleportPlayer: true);
            yield return WaitUntil(() => SceneManager.sceneCount == 1, 10f, "floor scene to unload");
            Assert.IsNull(world.CurrentFloorId);
            Assert.IsTrue(GameObject.Find("Environment"));
            Assert.IsTrue(world.TryGetSpawnPose(WorldIds.SpawnRuinsEntrance, out var ruinsPose));
            Assert.Less(Vector3.Distance(player.Root.position, ruinsPose.position), 0.5f);
            Assert.AreEqual(60f, player.Vitals.Health, "HP kept through floor travel");
            Assert.AreEqual(30f, player.Vitals.Mana, "MP kept through floor travel");

            player.Die();
            yield return WaitUntil(() => player.Vitals.IsAlive, 5f, "stub death coordinator respawn");
            Assert.IsTrue(world.TryGetSpawnPose(WorldIds.CheckpointRuinsEntrance, out var checkpoint));
            Assert.Less(Vector3.Distance(player.Root.position, checkpoint.position), 0.5f);
            Assert.AreEqual(1, progression.CallLog.Count(c => c.StartsWith(WorldIds.MainQuest)), "quest XP granted once");

            // A5: a save made inside a floor loads in the overworld: World leaves the floor in ReadFrom.
            // With floor 1 cleared, the entrance leads to the first uncleared floor (2).
            yield return null;
            Assert.AreEqual(WorldIds.Floor2, entrance.TargetFloorId);
            entrance.Interact();
            yield return WaitUntil(() => travel.IsInFloor, 10f, "floor 2 to load");
            Assert.AreEqual(WorldIds.Floor2, world.CurrentFloorId);
            var save = new SaveData();
            world.WriteTo(save);
            world.ReadFrom(save);
            Assert.IsFalse(travel.IsInFloor);
            Assert.IsNull(world.CurrentFloorId);
            yield return WaitUntil(() => SceneManager.sceneCount == 1, 10f, "floor scene to unload after a load");
            Assert.IsTrue(GameObject.Find("Environment"));
            Assert.IsTrue(world.State.IsFloorCleared(WorldIds.Floor1));

            // A4: death inside a floor: the respawn point leaves the floor, the player appears at the overworld checkpoint
            // and the cleared floor stays cleared.
            yield return null;
            entrance.Interact();
            yield return WaitUntil(() => travel.IsInFloor, 10f, "floor 2 to load again");
            Assert.AreEqual(WorldIds.Floor2, world.CurrentFloorId);
            player.Die();
            yield return WaitUntil(() => player.Vitals.IsAlive, 5f, "respawn after a death inside the floor");
            Assert.IsFalse(travel.IsInFloor);
            Assert.IsNull(world.CurrentFloorId);
            yield return WaitUntil(() => SceneManager.sceneCount == 1, 10f, "floor scene to unload after the death");
            Assert.IsTrue(GameObject.Find("Environment"));
            Assert.Less(Vector3.Distance(player.Root.position, checkpoint.position), 0.5f);
            Assert.IsTrue(world.State.IsFloorCleared(WorldIds.Floor1), "a cleared floor stays cleared after a death");
        }
    }
}
#endif

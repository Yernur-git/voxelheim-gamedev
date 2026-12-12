using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Voxelheim.Quests;
using Voxelheim.World.Testing;

namespace Voxelheim.World.Tests
{
    /// <summary>Builds the same quest data as the editor builder, plus stub systems, and cleans everything up.</summary>
    internal sealed class TestContent
    {
        private const string Main = WorldIds.MainQuest;
        private const string Ruins = WorldIds.RuinsQuest;
        private readonly List<Object> _objects = new List<Object>();

        public QuestDefinition MainQuest { get; }
        public QuestDefinition RuinsQuest { get; }

        /// <summary>The faction quests (only with <c>story: true</c>, otherwise null).</summary>
        public QuestDefinition IronQuest { get; }
        public QuestDefinition WildQuest { get; }
        public bool Story { get; }
        public StubInventory Inventory { get; }
        public StubProgression Progression { get; }
        public StubEnemyEncounters Encounters { get; }

        /// <summary>
        /// Default: the stage-2 chain (main → ruins). <paramref name="story"/>: the full story of WorldBuild.BuildQuests —
        /// main (no next; WorldState starts the faction quest) → iron_oath / wild_hunt → ruins with the scout step.
        /// </summary>
        public TestContent(bool story = false)
        {
            Story = story;
            MainQuest = Quest(Main, 100, 50, story ? null : Ruins,
                new QuestStepDefinition("talk_elder", new QuestObjectiveDefinition(ObjectiveType.TalkTo, WorldIds.Elder, 1, Main + ".obj.talk_elder")),
                new QuestStepDefinition("village_threat",
                    new QuestObjectiveDefinition(ObjectiveType.Gather, WorldIds.Wood, 3, Main + ".obj.gather_wood"),
                    new QuestObjectiveDefinition(ObjectiveType.Defeat, WorldIds.GoblinRaider, 3, Main + ".obj.defeat_goblins")),
                new QuestStepDefinition("return_elder", new QuestObjectiveDefinition(ObjectiveType.TalkTo, WorldIds.Elder, 1, Main + ".obj.return_elder")),
                new QuestStepDefinition("choose_faction", new QuestObjectiveDefinition(ObjectiveType.ChooseFaction, null, 1, Main + ".obj.choose_faction")));
            var ruinsSteps = new List<QuestStepDefinition>();
            if (story) ruinsSteps.Add(new QuestStepDefinition("talk_scout", new QuestObjectiveDefinition(ObjectiveType.TalkTo, WorldIds.Scout, 1, Ruins + ".obj.talk_scout")));
            ruinsSteps.AddRange(new[]
            {
                new QuestStepDefinition("clear_ruins_1", new QuestObjectiveDefinition(ObjectiveType.ClearFloor, WorldIds.Floor1, 1, Ruins + ".obj.clear_ruins_1")),
                new QuestStepDefinition("clear_ruins_2", new QuestObjectiveDefinition(ObjectiveType.ClearFloor, WorldIds.Floor2, 1, Ruins + ".obj.clear_ruins_2")),
                new QuestStepDefinition("clear_ruins_3", new QuestObjectiveDefinition(ObjectiveType.ClearFloor, WorldIds.Floor3, 1, Ruins + ".obj.clear_ruins_3")),
            });
            RuinsQuest = Quest(Ruins, 300, 150, null, ruinsSteps.ToArray());
            if (story)
            {
                const string io = WorldIds.IronQuest;
                IronQuest = Quest(io, 120, 60, Ruins,
                    new QuestStepDefinition("talk_captain", new QuestObjectiveDefinition(ObjectiveType.TalkTo, WorldIds.Captain, 1, io + ".obj.talk_captain")),
                    new QuestStepDefinition("forge_materials",
                        new QuestObjectiveDefinition(ObjectiveType.Gather, WorldIds.IronOre, 3, io + ".obj.gather_iron"),
                        new QuestObjectiveDefinition(ObjectiveType.Gather, WorldIds.Stone, 2, io + ".obj.gather_stone")),
                    new QuestStepDefinition("return_captain", new QuestObjectiveDefinition(ObjectiveType.TalkTo, WorldIds.Captain, 1, io + ".obj.return_captain")));
                IronQuest.SetRewardItemsForTooling(new[] { new QuestItemReward(WorldIds.KnightSword, 1) });
                const string wh = WorldIds.WildQuest;
                WildQuest = Quest(wh, 120, 60, Ruins,
                    new QuestStepDefinition("talk_ranger", new QuestObjectiveDefinition(ObjectiveType.TalkTo, WorldIds.Ranger, 1, wh + ".obj.talk_ranger")),
                    new QuestStepDefinition("hunt",
                        new QuestObjectiveDefinition(ObjectiveType.Defeat, WorldIds.GoblinRaider, 3, wh + ".obj.defeat_raiders"),
                        new QuestObjectiveDefinition(ObjectiveType.Gather, WorldIds.Wood, 2, wh + ".obj.gather_wood")),
                    new QuestStepDefinition("return_ranger", new QuestObjectiveDefinition(ObjectiveType.TalkTo, WorldIds.Ranger, 1, wh + ".obj.return_ranger")));
                WildQuest.SetRewardItemsForTooling(new[] { new QuestItemReward(WorldIds.HunterAxe, 1) });
            }

            Inventory = Add<StubInventory>("StubInventory");
            Progression = Add<StubProgression>("StubProgression");
            Encounters = Add<StubEnemyEncounters>("StubEnemyEncounters");
            Encounters.SpawnVisuals = false;
        }

        public QuestDefinition[] Quests => Story ? new[] { MainQuest, IronQuest, WildQuest, RuinsQuest } : new[] { MainQuest, RuinsQuest };

        public WorldState NewState()
        {
            var s = new WorldState(Quests, Main);
            s.BindRewards(Progression, Inventory);
            s.ResetForNewGame();
            return s;
        }

        /// <summary>A WorldProgress component with the test quests and stubs (Awake does not run in EditMode: call ResetForNewGame).</summary>
        public WorldProgress NewWorldProgress()
        {
            var wp = Add<WorldProgress>("WorldProgress");
            var so = new SerializedObject(wp);
            var list = so.FindProperty("quests");
            var quests = Quests;
            list.arraySize = quests.Length;
            for (var i = 0; i < quests.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = quests[i];
            so.FindProperty("progression.target").objectReferenceValue = Progression;
            so.FindProperty("inventory.target").objectReferenceValue = Inventory;
            so.FindProperty("encounters.target").objectReferenceValue = Encounters;
            so.ApplyModifiedPropertiesWithoutUndo();
            return wp;
        }

        /// <summary>Sets private serialized fields (paths like "world" or "vendorScreen.target").</summary>
        public static void Set(Object target, string path, Object value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(path).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void Set(Object target, string path, string value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(path).stringValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void Set(Object target, string path, bool value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(path).boolValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public T Add<T>(string name) where T : Component
        {
            var go = new GameObject(name);
            _objects.Add(go);
            return go.AddComponent<T>();
        }

        /// <summary>Plays the main quest up to the faction choice.</summary>
        public static void PlayUntilFactionChoice(WorldState s)
        {
            s.TalkTo(WorldIds.Elder);
            for (var i = 0; i < 3; i++) s.ReportGathered(new Core.ItemStack(WorldIds.Wood, 1));
            for (var i = 1; i <= 3; i++) s.ReportEnemyDefeated(new Core.EnemyDefeatedInfo("spawn.forest_edge#" + i, WorldIds.GoblinRaider, Vector3.zero, 10));
            s.TalkTo(WorldIds.Elder);
        }

        public void Dispose()
        {
            foreach (var o in _objects)
            {
                if (o != null) Object.DestroyImmediate(o);
            }
        }

        private QuestDefinition Quest(string id, int xp, int gold, string next, params QuestStepDefinition[] steps)
        {
            var q = ScriptableObject.CreateInstance<QuestDefinition>();
            q.SetContentForTooling(id + ".name", steps, xp, gold, next);
            var so = new SerializedObject(q);
            so.FindProperty("id").stringValue = id;
            so.ApplyModifiedPropertiesWithoutUndo();
            _objects.Add(q);
            return q;
        }
    }
}

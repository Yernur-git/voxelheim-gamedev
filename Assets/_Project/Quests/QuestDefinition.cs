using System;
using System.Collections.Generic;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Quests
{
    /// <summary>What an objective listens to.</summary>
    public enum ObjectiveType
    {
        /// <summary>Talk to the NPC <c>targetId</c> (npc.*). Required is always 1.</summary>
        TalkTo = 0,

        /// <summary>Gather <c>required</c> units of <c>targetId</c> (item.*) from resource nodes while the step is active.</summary>
        Gather = 1,

        /// <summary>Defeat <c>required</c> enemies of type <c>targetId</c> (enemy.*). Each encounter ID counts once.</summary>
        Defeat = 2,

        /// <summary>Pick a faction (no target). Completed by the world when the faction is set.</summary>
        ChooseFaction = 3,

        /// <summary>Clear the dungeon floor <c>targetId</c> (floor.*).</summary>
        ClearFloor = 4,
    }

    [Serializable]
    public sealed class QuestObjectiveDefinition
    {
        [SerializeField] private ObjectiveType type;
        [SerializeField, Tooltip("npc.*, item.*, enemy.* or floor.* depending on the type. Empty for ChooseFaction.")]
        private string targetId;
        [SerializeField, Min(1)] private int required = 1;
        [SerializeField, Tooltip("Localization key, e.g. quest.main_village_threat.obj.gather_wood")]
        private string textKey;

        public QuestObjectiveDefinition() { }

        public QuestObjectiveDefinition(ObjectiveType type, string targetId, int required, string textKey)
        {
            this.type = type;
            this.targetId = targetId;
            this.required = Mathf.Max(1, required);
            this.textKey = textKey;
        }

        public ObjectiveType Type => type;
        public string TargetId => targetId;
        public int Required => Mathf.Clamp(required, 1, QuestProgress.MaxCountPerObjective);
        public string TextKey => textKey;
    }

    /// <summary>A step is finished when all of its objectives are finished (they may be done in any order).</summary>
    [Serializable]
    public sealed class QuestStepDefinition
    {
        [SerializeField] private string stepId;
        [SerializeField] private List<QuestObjectiveDefinition> objectives = new List<QuestObjectiveDefinition>();

        public QuestStepDefinition() { }

        public QuestStepDefinition(string stepId, params QuestObjectiveDefinition[] objectives)
        {
            this.stepId = stepId;
            this.objectives = new List<QuestObjectiveDefinition>(objectives);
        }

        public string StepId => stepId;
        public IReadOnlyList<QuestObjectiveDefinition> Objectives => objectives;
    }

    /// <summary>An item given once when a quest is completed (through IInventory, by World).</summary>
    [Serializable]
    public sealed class QuestItemReward
    {
        [SerializeField, Tooltip("item.*")] private string itemId;
        [SerializeField, Min(1)] private int quantity = 1;

        public QuestItemReward() { }

        public QuestItemReward(string itemId, int quantity)
        {
            this.itemId = itemId;
            this.quantity = Mathf.Max(1, quantity);
        }

        public string ItemId => itemId;
        public int Quantity => Mathf.Max(1, quantity);
    }

    /// <summary>
    /// Immutable quest data: small explicit steps, a one-time XP/gold reward and an optional follow-up quest.
    /// Runtime state lives in <see cref="QuestProgress"/>; this asset is never written at runtime.
    /// </summary>
    [CreateAssetMenu(menuName = "Voxelheim/Quests/Quest Definition", fileName = "quest.new_quest")]
    public sealed class QuestDefinition : GameDefinition
    {
        [SerializeField, Tooltip("Localization key of the title, normally <id>.name")]
        private string nameKey;
        [SerializeField] private List<QuestStepDefinition> steps = new List<QuestStepDefinition>();
        [SerializeField, Min(0)] private int rewardXp;
        [SerializeField, Min(0)] private int rewardGold;
        [SerializeField, Tooltip("Quest started automatically when this one is completed (optional).")]
        private string nextQuestId;
        [SerializeField, Tooltip("Items given once on completion (e.g. a faction weapon).")]
        private List<QuestItemReward> rewardItems = new List<QuestItemReward>();

        public override string IdCategory => StableId.Quest;
        public string NameKey => string.IsNullOrEmpty(nameKey) ? Id + ".name" : nameKey;
        public IReadOnlyList<QuestStepDefinition> Steps => steps;
        public int RewardXp => rewardXp;
        public int RewardGold => rewardGold;
        public string NextQuestId => nextQuestId;
        public IReadOnlyList<QuestItemReward> RewardItems => rewardItems ?? (IReadOnlyList<QuestItemReward>)Array.Empty<QuestItemReward>();

        /// <summary>
        /// Editor tooling and tests only (the asset builder and EditMode tests). Never call at runtime:
        /// definitions are immutable while the game runs. The ID itself is set through the serialized field.
        /// </summary>
        public void SetContentForTooling(string titleKey, IEnumerable<QuestStepDefinition> questSteps, int xp, int gold, string nextQuest)
        {
            nameKey = titleKey;
            steps = new List<QuestStepDefinition>(questSteps);
            rewardXp = Mathf.Max(0, xp);
            rewardGold = Mathf.Max(0, gold);
            nextQuestId = nextQuest;
        }

        /// <summary>Editor tooling and tests only, like <see cref="SetContentForTooling"/>.</summary>
        public void SetRewardItemsForTooling(IEnumerable<QuestItemReward> items)
        {
            rewardItems = items != null ? new List<QuestItemReward>(items) : new List<QuestItemReward>();
        }
    }
}

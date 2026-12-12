using System;
using System.Collections.Generic;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Quests
{
    /// <summary>
    /// All started quests and the routing of world events to them. Plain C# (unit-tested).
    /// <see cref="QuestCompleted"/> fires exactly once per quest, only on a live transition (never on load),
    /// so the owner can safely grant the one-time reward in its handler.
    /// </summary>
    public sealed class QuestLog
    {
        private readonly Dictionary<string, QuestDefinition> _definitions = new Dictionary<string, QuestDefinition>(StringComparer.Ordinal);
        private readonly List<QuestProgress> _quests = new List<QuestProgress>();
        private readonly HashSet<string> _countedEncounters = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<QuestProgress> _justCompleted = new List<QuestProgress>();

        public QuestLog(IEnumerable<QuestDefinition> definitions)
        {
            if (definitions == null) return;
            foreach (var d in definitions)
            {
                if (d == null) continue;
                if (!d.HasValidId)
                {
                    Debug.LogError($"QuestLog: quest asset '{d.name}' has an invalid id '{d.Id}'.");
                    continue;
                }

                _definitions[d.Id] = d;
            }
        }

        /// <summary>Raised once per quest when its last step is finished. Rewards are granted by the listener.</summary>
        public event Action<QuestProgress> QuestCompleted;

        /// <summary>Raised when any counter, step or the active quest changed.</summary>
        public event Action ObjectiveChanged;

        public IReadOnlyList<QuestProgress> Quests => _quests;

        public QuestDefinition GetDefinition(string questId) =>
            questId != null && _definitions.TryGetValue(questId, out var d) ? d : null;

        public QuestProgress Find(string questId)
        {
            for (var i = 0; i < _quests.Count; i++)
            {
                if (string.Equals(_quests[i].QuestId, questId, StringComparison.Ordinal)) return _quests[i];
            }

            return null;
        }

        public bool IsCompleted(string questId) => Find(questId)?.IsCompleted == true;

        /// <summary>The first started quest that is not completed (the main chain is started in order).</summary>
        public QuestProgress ActiveQuest
        {
            get
            {
                for (var i = 0; i < _quests.Count; i++)
                {
                    if (!_quests[i].IsCompleted) return _quests[i];
                }

                return null;
            }
        }

        public ObjectiveInfo CurrentObjective => ActiveQuest?.CurrentObjective ?? default;

        public bool IsAwaiting(ObjectiveType type)
        {
            for (var i = 0; i < _quests.Count; i++)
            {
                if (_quests[i].IsAwaiting(type)) return true;
            }

            return false;
        }

        /// <summary>Starts a quest once. False for unknown or already started quests.</summary>
        public bool TryStart(string questId)
        {
            var def = GetDefinition(questId);
            if (def == null || Find(questId) != null) return false;

            var progress = new QuestProgress(def);
            _quests.Add(progress);
            if (progress.IsCompleted) Complete(progress); // a quest without steps
            ObjectiveChanged?.Invoke();
            return true;
        }

        public void Clear()
        {
            _quests.Clear();
            _countedEncounters.Clear();
        }

        public bool NotifyTalkedTo(string npcId) => Dispatch(ObjectiveType.TalkTo, npcId, 1);

        public bool NotifyGathered(string itemId, int amount) => Dispatch(ObjectiveType.Gather, itemId, amount);

        /// <summary>Counts each encounter ID at most once (duplicate events are ignored).</summary>
        public bool NotifyEnemyDefeated(string encounterId, string enemyTypeId)
        {
            if (string.IsNullOrEmpty(encounterId) || !_countedEncounters.Add(encounterId)) return false;
            return Dispatch(ObjectiveType.Defeat, enemyTypeId, 1);
        }

        public bool NotifyFactionChosen(string factionId) => Dispatch(ObjectiveType.ChooseFaction, factionId, 1);

        public bool NotifyFloorCleared(string floorId) => Dispatch(ObjectiveType.ClearFloor, floorId, 1);

        public void WriteTo(List<QuestSaveData> target)
        {
            target.Clear();
            for (var i = 0; i < _quests.Count; i++) target.Add(_quests[i].ToSave());
        }

        /// <summary>Replaces all state from a save. Unknown or duplicate quest IDs are skipped. No events, no rewards.</summary>
        public void ReadFrom(List<QuestSaveData> source)
        {
            Clear();
            if (source == null) return;
            foreach (var data in source)
            {
                if (data == null) continue;
                var def = GetDefinition(data.questId);
                if (def == null)
                {
                    Debug.LogWarning($"QuestLog: save contains unknown quest '{data.questId}', skipped.");
                    continue;
                }

                if (Find(data.questId) != null) continue;
                var progress = new QuestProgress(def);
                progress.Load(data);
                _quests.Add(progress);
            }
        }

        private bool Dispatch(ObjectiveType type, string targetId, int amount)
        {
            var changed = false;
            _justCompleted.Clear();
            var count = _quests.Count;
            for (var i = 0; i < count; i++)
            {
                var q = _quests[i];
                if (q.IsCompleted || !q.Apply(type, targetId, amount)) continue;
                changed = true;
                if (q.IsCompleted) _justCompleted.Add(q);
            }

            if (_justCompleted.Count > 0)
            {
                var done = _justCompleted.ToArray();
                _justCompleted.Clear();
                foreach (var q in done) Complete(q);
            }

            if (changed) ObjectiveChanged?.Invoke();
            return changed;
        }

        private void Complete(QuestProgress q)
        {
            QuestCompleted?.Invoke(q);
            var next = q.Definition.NextQuestId;
            if (!string.IsNullOrEmpty(next)) TryStart(next);
        }
    }
}

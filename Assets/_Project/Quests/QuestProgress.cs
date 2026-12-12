using System;
using Voxelheim.Core;

namespace Voxelheim.Quests
{
    /// <summary>
    /// Runtime state of one quest: the current step and the counters of its objectives.
    /// Only objectives of the current step count; finished steps advance automatically.
    /// Saved as <see cref="QuestSaveData"/>: stage = step index, progress = counters packed 8 bits each.
    /// </summary>
    public sealed class QuestProgress
    {
        public const int MaxObjectivesPerStep = 4;
        public const int MaxCountPerObjective = 255;

        private readonly int[] _counts = new int[MaxObjectivesPerStep];

        public QuestProgress(QuestDefinition definition)
        {
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
            SkipEmptySteps();
        }

        public QuestDefinition Definition { get; }
        public string QuestId => Definition.Id;
        public int StepIndex { get; private set; }
        public bool IsCompleted { get; private set; }

        public QuestStepDefinition CurrentStep =>
            IsCompleted || StepIndex >= Definition.Steps.Count ? null : Definition.Steps[StepIndex];

        public int GetCount(int objectiveIndex) =>
            objectiveIndex >= 0 && objectiveIndex < MaxObjectivesPerStep ? _counts[objectiveIndex] : 0;

        /// <summary>True when the current step has an unfinished objective of this type.</summary>
        public bool IsAwaiting(ObjectiveType type)
        {
            var step = CurrentStep;
            if (step == null) return false;
            for (var i = 0; i < step.Objectives.Count && i < MaxObjectivesPerStep; i++)
            {
                var o = step.Objectives[i];
                if (o.Type == type && _counts[i] < o.Required) return true;
            }

            return false;
        }

        /// <summary>
        /// Applies an event to the current step. Returns true if a counter changed (the step may have
        /// advanced and the quest may now be completed).
        /// </summary>
        public bool Apply(ObjectiveType type, string targetId, int amount)
        {
            var step = CurrentStep;
            if (step == null || amount <= 0) return false;

            var changed = false;
            for (var i = 0; i < step.Objectives.Count && i < MaxObjectivesPerStep; i++)
            {
                var o = step.Objectives[i];
                if (o.Type != type || _counts[i] >= o.Required) continue;
                if (!string.IsNullOrEmpty(o.TargetId) && !string.Equals(o.TargetId, targetId, StringComparison.Ordinal)) continue;

                _counts[i] = Math.Min(o.Required, _counts[i] + amount);
                changed = true;
            }

            if (changed && IsStepDone(step)) Advance();
            return changed;
        }

        /// <summary>The first unfinished objective of the current step (what the HUD shows).</summary>
        public ObjectiveInfo CurrentObjective
        {
            get
            {
                var step = CurrentStep;
                if (step == null) return default;
                for (var i = 0; i < step.Objectives.Count && i < MaxObjectivesPerStep; i++)
                {
                    var o = step.Objectives[i];
                    if (_counts[i] < o.Required) return new ObjectiveInfo(QuestId, o.TextKey, _counts[i], o.Required);
                }

                return default;
            }
        }

        public QuestSaveData ToSave()
        {
            var packed = 0;
            for (var i = 0; i < MaxObjectivesPerStep; i++) packed |= (_counts[i] & 0xFF) << (8 * i);
            return new QuestSaveData { questId = QuestId, stage = StepIndex, progress = packed, completed = IsCompleted };
        }

        /// <summary>Restores saved state; out-of-range values are clamped. Never raises rewards.</summary>
        public void Load(QuestSaveData data)
        {
            Array.Clear(_counts, 0, _counts.Length);
            IsCompleted = data.completed || data.stage >= Definition.Steps.Count;
            if (IsCompleted)
            {
                StepIndex = Definition.Steps.Count;
                return;
            }

            StepIndex = Math.Max(0, data.stage);
            var step = Definition.Steps[StepIndex];
            for (var i = 0; i < step.Objectives.Count && i < MaxObjectivesPerStep; i++)
            {
                var value = (data.progress >> (8 * i)) & 0xFF;
                _counts[i] = Math.Min(step.Objectives[i].Required, value);
            }

            if (IsStepDone(step)) Advance();
        }

        private bool IsStepDone(QuestStepDefinition step)
        {
            for (var i = 0; i < step.Objectives.Count && i < MaxObjectivesPerStep; i++)
            {
                if (_counts[i] < step.Objectives[i].Required) return false;
            }

            return true;
        }

        private void Advance()
        {
            StepIndex++;
            Array.Clear(_counts, 0, _counts.Length);
            SkipEmptySteps();
        }

        private void SkipEmptySteps()
        {
            while (StepIndex < Definition.Steps.Count && Definition.Steps[StepIndex].Objectives.Count == 0) StepIndex++;
            if (StepIndex >= Definition.Steps.Count) IsCompleted = true;
        }
    }
}

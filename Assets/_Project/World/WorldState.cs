using System;
using System.Collections.Generic;
using UnityEngine;
using Voxelheim.Core;
using Voxelheim.Quests;

namespace Voxelheim.World
{
    /// <summary>
    /// All World &amp; Quests progress as plain C# (unit-tested): quests, faction choice, cleared floors,
    /// checkpoint, the win state and the encounter ID sequence (<see cref="EncounterIds"/>). <see cref="WorldProgress"/> is the thin MonoBehaviour around it.
    /// Quest rewards (XP through <see cref="IProgression.TryGrantXp"/>, gold through <see cref="IInventory.AddGold"/>)
    /// are granted here exactly once, on the live completion of a quest — never when a save is loaded.
    /// </summary>
    public sealed class WorldState
    {
        private static readonly IReadOnlyList<FactionInfo> FactionList = BuildFactions();

        private readonly string _firstQuestId;
        private readonly List<ItemStack> _pendingRewards = new List<ItemStack>();
        private IProgression _progression;
        private IInventory _inventory;

        public WorldState(IEnumerable<QuestDefinition> quests, string firstQuestId)
        {
            _firstQuestId = firstQuestId;
            Quests = new QuestLog(quests);
            Quests.ObjectiveChanged += () => ObjectiveChanged?.Invoke(CurrentObjective);
            Quests.QuestCompleted += OnQuestCompleted;
        }

        public QuestLog Quests { get; }
        public string FactionId { get; private set; }
        public string CurrentFloorId { get; private set; }
        public string HighestClearedFloorId { get; private set; }
        public string CheckpointId { get; private set; }
        public bool IsGameCompleted { get; private set; }

        /// <summary>Next value <see cref="TakeEncounterSequence"/> returns; saved in <see cref="WorldSaveData.nextEncounterSequence"/>.</summary>
        public int NextEncounterSequence { get; private set; } = EncounterIds.FirstSequence;

        /// <summary>The factions of the elder's choice (<see cref="IFactionChoice.Factions"/>).</summary>
        public IReadOnlyList<FactionInfo> Factions => FactionList;

        public ObjectiveInfo CurrentObjective => Quests.CurrentObjective;
        public bool IsAwaitingFactionChoice => FactionId == null && Quests.IsAwaiting(ObjectiveType.ChooseFaction);

        /// <summary>
        /// The ruins entrance opens once the ruins quest has started and its "talk to the scout" step (if the content has
        /// one) is done: after the faction quest in the full game, right after the main quest in older content.
        /// </summary>
        public bool IsRuinsUnlocked
        {
            get
            {
                var ruins = Quests.Find(WorldIds.RuinsQuest);
                if (ruins == null) return false;
                if (ruins.IsCompleted) return true;
                var step = ruins.CurrentStep;
                if (step == null) return true;
                foreach (var o in step.Objectives)
                {
                    if (o.Type == ObjectiveType.TalkTo && o.TargetId == WorldIds.Scout) return false;
                }

                return true;
            }
        }

        /// <summary>Item rewards waiting for room in the inventory (delivered on the next talk or <see cref="TryDeliverPendingRewards"/>).</summary>
        public IReadOnlyList<ItemStack> PendingRewards => _pendingRewards;

        /// <summary>The first floor that is not cleared yet; the last floor when all are cleared (the entrance takes the player there).</summary>
        public string FirstUnclearedFloorId
        {
            get
            {
                foreach (var f in WorldIds.Floors)
                {
                    if (!IsFloorCleared(f)) return f;
                }

                return WorldIds.Floors[WorldIds.Floors.Length - 1];
            }
        }

        /// <summary>
        /// Type and target of the first unfinished objective of the active quest (for the minimap's objective arrow).
        /// False when no quest is active.
        /// </summary>
        public bool TryGetCurrentObjectiveTarget(out ObjectiveType type, out string targetId)
        {
            type = default;
            targetId = null;
            var quest = Quests.ActiveQuest;
            var step = quest?.CurrentStep;
            if (step == null) return false;
            for (var i = 0; i < step.Objectives.Count; i++)
            {
                var o = step.Objectives[i];
                if (quest.GetCount(i) >= o.Required) continue;
                type = o.Type;
                targetId = o.TargetId;
                return true;
            }

            return false;
        }

        /// <summary>Checkpoint if one was reached, otherwise the village start.</summary>
        public string RespawnPointId => string.IsNullOrEmpty(CheckpointId) ? WorldIds.SpawnVillageStart : CheckpointId;

        public event Action<string> FactionChanged;

        /// <summary>Raised when the elder offers the faction choice (the quest waits for it and the player talked to him).</summary>
        public event Action FactionChoiceRequested;
        public event Action<ObjectiveInfo> ObjectiveChanged;
        public event Action<string> QuestCompleted;
        public event Action<string> FloorCleared;
        public event Action GameCompleted;

        /// <summary>Items that just entered the inventory: gathered resources and quest/floor rewards (HUD feedback only).</summary>
        public event Action<ItemStack> ResourceCollected;

        /// <summary>Raised with the localization key of a short world message (e.g. a reward kept for later).</summary>
        public event Action<string> Feedback;

        public void BindRewards(IProgression progression, IInventory inventory)
        {
            _progression = progression;
            _inventory = inventory;
        }

        public void ResetForNewGame()
        {
            var hadFaction = FactionId != null;
            Quests.Clear();
            _pendingRewards.Clear();
            FactionId = null;
            CurrentFloorId = null;
            HighestClearedFloorId = null;
            CheckpointId = null;
            IsGameCompleted = false;
            NextEncounterSequence = EncounterIds.FirstSequence;
            if (hadFaction) FactionChanged?.Invoke(null);
            if (!Quests.TryStart(_firstQuestId)) ObjectiveChanged?.Invoke(CurrentObjective);
        }

        /// <summary>
        /// Talk to an NPC: advances TalkTo objectives and returns the localization key of the NPC's line (also the ID of
        /// the conversation, see <see cref="WorldDialogues"/>). For the elder offering the faction choice,
        /// FactionChoiceRequested is raised here unless <paramref name="deferFactionChoice"/> is true: the NPC then shows
        /// its dialogue first and calls <see cref="RequestFactionChoice"/> when the dialogue is closed.
        /// </summary>
        public string TalkTo(string npcId, bool deferFactionChoice = false)
        {
            TryDeliverPendingRewards();
            switch (npcId)
            {
                case WorldIds.Elder:
                    return TalkToElder(deferFactionChoice);
                case WorldIds.Captain:
                case WorldIds.Ranger:
                    return TalkToLeader(npcId);
                case WorldIds.Scout:
                    return TalkToScout();
                default:
                    Quests.NotifyTalkedTo(npcId);
                    return npcId + ".line.greet";
            }
        }

        /// <summary>Raises FactionChoiceRequested if the elder's choice is pending. True when it was raised.</summary>
        public bool RequestFactionChoice()
        {
            if (!IsAwaitingFactionChoice) return false;
            FactionChoiceRequested?.Invoke();
            return true;
        }

        private string TalkToElder(bool deferFactionChoice)
        {
            var main = Quests.Find(WorldIds.MainQuest);
            var before = main?.StepIndex ?? -1;
            Quests.NotifyTalkedTo(WorldIds.Elder);
            if (IsAwaitingFactionChoice)
            {
                if (!deferFactionChoice) FactionChoiceRequested?.Invoke();
                return "npc.elder.line.choose_faction";
            }

            if (main == null) return "npc.elder.line.greet";
            if (!main.IsCompleted)
            {
                if (before == 0 && main.StepIndex > 0) return "npc.elder.line.quest_start";
                return "npc.elder.line.in_progress";
            }

            if (IsGameCompleted) return "npc.elder.line.victory";
            var factionQuest = Quests.Find(WorldIds.FactionQuest(FactionId));
            if (factionQuest != null && !factionQuest.IsCompleted)
                return FactionId == WorldIds.IronOrder ? "npc.elder.line.see_captain" : "npc.elder.line.see_ranger";
            if (!IsRuinsUnlocked && Quests.Find(WorldIds.RuinsQuest) != null) return "npc.elder.line.see_scout";
            return "npc.elder.line.go_ruins";
        }

        /// <summary>Captain Aldric (Iron Order) or Sylva (Wildborn): gives and takes the faction quest.</summary>
        private string TalkToLeader(string npcId)
        {
            var own = npcId == WorldIds.Captain ? WorldIds.IronOrder : WorldIds.Wildborn;
            if (FactionId == null)
            {
                Quests.NotifyTalkedTo(npcId);
                return npcId + ".line.greet";
            }

            if (FactionId != own)
            {
                Quests.NotifyTalkedTo(npcId);
                return npcId + ".line.other_faction";
            }

            var quest = Quests.Find(WorldIds.FactionQuest(own));
            var before = quest?.StepIndex ?? -1;
            var wasCompleted = quest?.IsCompleted == true;
            Quests.NotifyTalkedTo(npcId);
            if (quest == null) return npcId + ".line.greet";
            if (wasCompleted) return IsGameCompleted ? npcId + ".line.victory" : npcId + ".line.after";
            if (quest.IsCompleted) return npcId + ".line.reward";
            if (before == 0 && quest.StepIndex > 0) return npcId + ".line.quest_start";
            return npcId + ".line.in_progress";
        }

        /// <summary>Scout Tamsin at the ruins gate: opens the ruins (first step of the ruins quest).</summary>
        private string TalkToScout()
        {
            var ruins = Quests.Find(WorldIds.RuinsQuest);
            var wasLocked = !IsRuinsUnlocked;
            Quests.NotifyTalkedTo(WorldIds.Scout);
            if (ruins == null) return "npc.scout.line.greet";
            if (IsGameCompleted) return "npc.scout.line.victory";
            if (wasLocked && IsRuinsUnlocked) return "npc.scout.line.quest_start";
            return "npc.scout.line.in_progress";
        }

        /// <summary>Called by resource nodes after the inventory accepted the items.</summary>
        public void ReportGathered(ItemStack stack)
        {
            if (string.IsNullOrEmpty(stack.ItemId) || stack.Quantity <= 0) return;
            ResourceCollected?.Invoke(stack);
            Quests.NotifyGathered(stack.ItemId, stack.Quantity);
        }

        /// <summary>Counts each encounter ID once for quest objectives (duplicate events are ignored).</summary>
        public bool ReportEnemyDefeated(in EnemyDefeatedInfo info) => Quests.NotifyEnemyDefeated(info.EncounterId, info.EnemyTypeId);

        /// <summary>
        /// Sets the faction once, and only while a quest is asking for it. Returns false for a second choice,
        /// an unknown faction or when no choice is pending.
        /// </summary>
        public bool TryChooseFaction(string factionId)
        {
            if (FactionId != null || !WorldIds.IsFaction(factionId) || !Quests.IsAwaiting(ObjectiveType.ChooseFaction)) return false;
            FactionId = factionId;
            FactionChanged?.Invoke(factionId);
            Quests.NotifyFactionChosen(factionId);
            return true;
        }

        /// <summary>
        /// Returns a sequence value that was never returned before in this save and advances the counter.
        /// Called for every overworld spawn and once per dungeon floor entry (<see cref="EncounterIds"/>).
        /// </summary>
        public int TakeEncounterSequence()
        {
            var value = NextEncounterSequence;
            NextEncounterSequence = value == int.MaxValue ? value : value + 1;
            return value;
        }

        public void EnterFloor(string floorId) => CurrentFloorId = floorId;
        public void ExitFloor() => CurrentFloorId = null;

        public bool SetCheckpoint(string checkpointId)
        {
            if (!IsValidRespawnId(checkpointId)) return false;
            CheckpointId = checkpointId;
            return true;
        }

        public bool IsFloorCleared(string floorId)
        {
            var i = WorldIds.FloorIndex(floorId);
            return i >= 0 && i <= WorldIds.FloorIndex(HighestClearedFloorId);
        }

        /// <summary>Records a cleared floor once; clearing the last floor completes the game (once).</summary>
        public bool MarkFloorCleared(string floorId)
        {
            var i = WorldIds.FloorIndex(floorId);
            if (i < 0 || IsFloorCleared(floorId)) return false;
            HighestClearedFloorId = floorId;
            GrantFloorReward(floorId); // live first clear only: ReadFrom never calls MarkFloorCleared
            FloorCleared?.Invoke(floorId);
            Quests.NotifyFloorCleared(floorId);
            if (i == WorldIds.Floors.Length - 1 && !IsGameCompleted)
            {
                IsGameCompleted = true;
                GameCompleted?.Invoke();
            }

            return true;
        }

        /// <summary>
        /// A floor that was cleared earlier (e.g. before this content existed) while the ruins quest still waits for it:
        /// counts it now, live (called when the player walks into the cleared floor). False when nothing was waiting.
        /// </summary>
        public bool SyncClearedFloorObjective(string floorId)
        {
            // Earlier floors first: an old save may wait for floor 1 while the player walks into cleared floor 2.
            var last = WorldIds.FloorIndex(floorId);
            var any = false;
            for (var i = 0; i <= last; i++)
            {
                if (IsFloorCleared(WorldIds.Floors[i]) && Quests.NotifyFloorCleared(WorldIds.Floors[i])) any = true;
            }

            return any;
        }

        /// <summary>Delivers rewards kept because the inventory was full. Returns how many stacks were delivered.</summary>
        public int TryDeliverPendingRewards()
        {
            if (_pendingRewards.Count == 0 || _inventory == null) return 0;
            var delivered = 0;
            for (var i = 0; i < _pendingRewards.Count;)
            {
                var r = _pendingRewards[i];
                if (_inventory.TryAdd(r.ItemId, r.Quantity) == InventoryResult.Success)
                {
                    _pendingRewards.RemoveAt(i);
                    delivered++;
                    ResourceCollected?.Invoke(r);
                    Debug.Log($"[World] pending reward delivered: {r.ItemId} x{r.Quantity}");
                }
                else i++;
            }

            return delivered;
        }

        private void GiveItem(string itemId, int quantity, string source)
        {
            if (string.IsNullOrEmpty(itemId) || quantity <= 0) return;
            var stack = new ItemStack(itemId, quantity);
            if (_inventory == null)
            {
                Debug.LogError($"WorldState: no IInventory bound, item reward {itemId} of {source} kept for later.");
                _pendingRewards.Add(stack);
                return;
            }

            var result = _inventory.TryAdd(itemId, quantity);
            if (result == InventoryResult.Success)
            {
                ResourceCollected?.Invoke(stack);
                return;
            }

            // Never lose a reward: keep it (saved) and deliver it when there is room.
            Debug.LogWarning($"WorldState: {itemId} x{quantity} from {source} could not be added ({result}); kept for later.");
            _pendingRewards.Add(stack);
            Feedback?.Invoke("ui.world.feedback.reward_kept");
        }

        private void GrantFloorReward(string floorId)
        {
            if (!WorldIds.TryGetFloorReward(floorId, out var gold, out var itemId, out var quantity)) return;
            if (gold > 0)
            {
                if (_inventory == null) Debug.LogError($"WorldState: no IInventory bound, gold reward of {floorId} lost.");
                else _inventory.AddGold(gold);
            }

            GiveItem(itemId, quantity, floorId);
            Debug.Log($"[World] {floorId} first clear reward: +{gold} gold, {itemId} x{quantity}.");
        }

        public void WriteTo(WorldSaveData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            data.factionId = FactionId;
            if (data.quests == null) data.quests = new List<QuestSaveData>();
            Quests.WriteTo(data.quests);
            data.highestClearedFloorId = HighestClearedFloorId;
            data.checkpointId = CheckpointId;
            data.gameCompleted = IsGameCompleted;
            data.nextEncounterSequence = NextEncounterSequence;
            if (data.pendingRewards == null) data.pendingRewards = new List<ItemStackData>();
            data.pendingRewards.Clear();
            foreach (var r in _pendingRewards) data.pendingRewards.Add(new ItemStackData { itemId = r.ItemId, quantity = r.Quantity });
        }

        /// <summary>Loads validated data. Invalid IDs fall back to safe defaults. Never grants rewards.</summary>
        public void ReadFrom(WorldSaveData data)
        {
            if (data == null)
            {
                ResetForNewGame();
                return;
            }

            var oldFaction = FactionId;
            Quests.ReadFrom(data.quests);
            FactionId = WorldIds.IsFaction(data.factionId) ? data.factionId : null;
            HighestClearedFloorId = WorldIds.FloorIndex(data.highestClearedFloorId) >= 0 ? data.highestClearedFloorId : null;
            CheckpointId = IsValidRespawnId(data.checkpointId) ? data.checkpointId : null;
            IsGameCompleted = data.gameCompleted;
            NextEncounterSequence = Math.Max(EncounterIds.FirstSequence, data.nextEncounterSequence);
            CurrentFloorId = null;
            _pendingRewards.Clear();
            if (data.pendingRewards != null)
            {
                foreach (var r in data.pendingRewards)
                {
                    if (r != null && StableId.IsValid(r.itemId, StableId.Item) && r.quantity > 0) _pendingRewards.Add(new ItemStack(r.itemId, r.quantity));
                }
            }

            if (Quests.Find(_firstQuestId) == null) Quests.TryStart(_firstQuestId);
            // A save with the faction chosen but without its quest (older content): start it now, without rewards.
            if (FactionId != null && Quests.IsCompleted(WorldIds.MainQuest)) Quests.TryStart(WorldIds.FactionQuest(FactionId));
            if (FactionId != oldFaction) FactionChanged?.Invoke(FactionId);
            ObjectiveChanged?.Invoke(CurrentObjective);
        }

        private static IReadOnlyList<FactionInfo> BuildFactions()
        {
            var list = new List<FactionInfo>(WorldIds.Factions.Length);
            foreach (var id in WorldIds.Factions) list.Add(FactionInfo.FromId(id));
            return list.AsReadOnly();
        }

        private static bool IsValidRespawnId(string id) =>
            StableId.IsValid(id, StableId.Checkpoint) || StableId.IsValid(id, StableId.Spawn);

        private void OnQuestCompleted(QuestProgress quest)
        {
            var def = quest.Definition;
            if (def.RewardXp > 0)
            {
                if (_progression == null) Debug.LogError($"WorldState: no IProgression bound, XP reward of {def.Id} lost.");
                else if (!_progression.TryGrantXp(def.RewardXp, def.Id)) Debug.LogWarning($"WorldState: XP for {def.Id} was already granted.");
            }

            if (def.RewardGold > 0)
            {
                if (_inventory == null) Debug.LogError($"WorldState: no IInventory bound, gold reward of {def.Id} lost.");
                else _inventory.AddGold(def.RewardGold);
            }

            foreach (var item in def.RewardItems)
            {
                if (item != null) GiveItem(item.ItemId, item.Quantity, def.Id);
            }

            Debug.Log($"[Quest] {def.Id} completed: +{def.RewardXp} XP, +{def.RewardGold} gold, {def.RewardItems.Count} item reward(s).");
            QuestCompleted?.Invoke(def.Id);

            // The main quest ends with the faction choice: the chosen faction's own quest follows (not a fixed nextQuestId).
            if (def.Id == WorldIds.MainQuest && FactionId != null && Quests.TryStart(WorldIds.FactionQuest(FactionId)))
                Debug.Log($"[Quest] {WorldIds.FactionQuest(FactionId)} started for {FactionId}.");
        }
    }
}

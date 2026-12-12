using UnityEngine;

namespace Voxelheim.World
{
    /// <summary>
    /// The ruins entrance: sealed (barricade, <see cref="CanInteract"/> false, prompt "Sealed") until the ruins are
    /// unlocked (<see cref="WorldState.IsRuinsUnlocked"/>: the scout's briefing), then enters the first floor that is not
    /// cleared yet (floor 1 when <see cref="firstUnclearedFloor"/> is off).
    /// </summary>
    public sealed class DungeonEntrance : Interactable
    {
        [SerializeField] private FloorTravel travel;
        [SerializeField] private string floorId = WorldIds.Floor1;
        [SerializeField, Tooltip("Enter the first floor that is not cleared yet instead of always floorId.")]
        private bool firstUnclearedFloor = true;
        [SerializeField, Tooltip("Shown while the ruins are sealed (barricade with its collider).")]
        private GameObject lockedVisual;

        private bool Unlocked => world != null && world.State.IsRuinsUnlocked;
        public override string PromptKey => Unlocked ? "ui.world.prompt.enter_ruins" : "ui.world.prompt.sealed";

        public override bool CanInteract => base.CanInteract && Unlocked && travel != null && !travel.IsBusy && !travel.IsInFloor;

        protected override void OnEnable()
        {
            base.OnEnable();
            if (world != null)
            {
                world.State.QuestCompleted += OnQuestCompleted;
                world.State.ObjectiveChanged += OnObjectiveChanged;
            }

            Refresh();
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            if (world != null)
            {
                world.State.QuestCompleted -= OnQuestCompleted;
                world.State.ObjectiveChanged -= OnObjectiveChanged;
            }
        }

        private void Start() => Refresh(); // after a save was loaded in Awake/Start order

        private void OnQuestCompleted(string questId) => Refresh();
        private void OnObjectiveChanged(Voxelheim.Core.ObjectiveInfo _) => Refresh();

        /// <summary>The floor this entrance takes the player to now.</summary>
        public string TargetFloorId => firstUnclearedFloor && world != null ? world.State.FirstUnclearedFloorId : floorId;

        private void Refresh()
        {
            if (lockedVisual != null) lockedVisual.SetActive(!Unlocked);
            RefreshPrompt();
        }

        protected override void OnInteract()
        {
            var target = TargetFloorId;
            if (travel.EnterFloor(target)) Say(() => T(target + ".name"), 2f);
        }
    }
}

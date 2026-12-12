using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.World
{
    /// <summary>Wood / stone / iron node. Gathered items go to <see cref="IInventory"/>; the world is told after success.</summary>
    public sealed class ResourceNode : Interactable
    {
        [SerializeField] private string itemId = WorldIds.Wood;
        [SerializeField, Min(1)] private int amountPerGather = 1;
        [SerializeField, Min(1)] private int charges = 2;
        [SerializeField, Min(0f)] private float regrowSeconds = 30f;
        [SerializeField, Tooltip("Localization key of the prompt, e.g. ui.world.prompt.gather_wood")]
        private string promptKey = "ui.world.prompt.gather_wood";
        [SerializeField, Tooltip("Localization key of the resource name used in '+1 Wood'.")]
        private string resourceNameKey = "ui.world.res.wood";
        [SerializeField] private GameObject availableVisual;
        [SerializeField] private GameObject depletedVisual;

        private ResourceNodeLogic _logic;

        public ResourceNodeLogic Logic => _logic ??= new ResourceNodeLogic(itemId, amountPerGather, charges, regrowSeconds);
        public override string PromptKey => Logic.IsAvailable ? promptKey : "ui.world.feedback.regrowing";

        /// <summary>False while depleted (regrowing). A full inventory still allows the attempt, which reports it.</summary>
        public override bool CanInteract => base.CanInteract && Logic.IsAvailable;

        protected override void Awake()
        {
            base.Awake();
            ApplyVisual();
        }

        protected override void Update()
        {
            base.Update();
            if (Logic.Tick(Time.time))
            {
                ApplyVisual();
                RefreshPrompt();
            }
        }

        protected override void OnInteract()
        {
            var inventory = world != null ? world.Inventory : null;
            var result = Logic.TryGather(inventory, Time.time);
            switch (result)
            {
                case GatherResult.Gathered:
                    var amount = Logic.Amount;
                    Say(() => $"+{amount} {T(resourceNameKey)}", 1.5f);
                    if (world != null) world.State.ReportGathered(new ItemStack(itemId, Logic.Amount));
                    if (!Logic.IsAvailable)
                    {
                        ApplyVisual();
                        RefreshPrompt();
                    }

                    break;
                case GatherResult.InventoryFull:
                    Say(() => T("ui.world.feedback.inventory_full"), 2.5f);
                    break;
                case GatherResult.Depleted:
                    Say(() => T("ui.world.feedback.regrowing"), 2f);
                    break;
                default:
                    Debug.LogWarning($"[World] {name}: gathering {itemId} failed ({(inventory == null ? "no IInventory" : Logic.LastInventoryResult.ToString())}).", this);
                    break;
            }
        }

        private void ApplyVisual()
        {
            if (availableVisual != null) availableVisual.SetActive(Logic.IsAvailable);
            if (depletedVisual != null) depletedVisual.SetActive(!Logic.IsAvailable);
        }
    }
}

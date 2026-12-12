using UnityEngine;
using UnityEngine.UI;

namespace Voxelheim.UI
{
    /// <summary>
    /// Compact HUD. Bottom centre, a hotbar: HP and MP bars, a thin XP bar, the two combat slots between the two potion
    /// quick slots (on touch screens the combat slots move to the right edge as the attack/spell buttons, see
    /// <see cref="HudLayout"/>). Top-left: the level badge and the current objective (text only). Top-right: the round
    /// minimap (<see cref="HudMinimap"/>) with small pause / bag / shop buttons and gold under it. Name, level and health
    /// above the active enemy (<see cref="HudTargetFrame"/>), a wide boss bar at the top centre (<see cref="HudBossBar"/>)
    /// and the notifications (<see cref="HudNotifications"/>).
    /// </summary>
    public sealed class HudScreen : UIScreen
    {
        [SerializeField] private UIBar healthBar;
        [SerializeField] private UIBar manaBar;
        [SerializeField] private UIBar xpBar;
        [SerializeField] private Text levelText;
        [SerializeField] private Text objectiveText;
        [SerializeField] private Text goldText;
        [SerializeField] private Button inventoryButton;
        [SerializeField] private Button pauseButton;
        [SerializeField] private Button vendorButton;
        [SerializeField, Tooltip("The two active combat slots (ICombatSlots).")]
        private CombatSlotView[] combatSlots = new CombatSlotView[0];
        [SerializeField] private HudTargetFrame targetFrame;
        [SerializeField, Tooltip("Top-right area of the minimap.")]
        private RectTransform minimapSlot;
        [SerializeField, Tooltip("Minimap of IWorldMap inside the minimap slot.")]
        private HudMinimap minimap;
        [SerializeField, Tooltip("Wide boss health bar (top centre).")]
        private HudBossBar bossBar;
        [SerializeField, Tooltip("Health and mana potion quick slots of the hotbar.")]
        private PotionQuickSlot[] potionSlots = new PotionQuickSlot[0];
        [SerializeField] private HudNotifications notifications;
        [SerializeField, Tooltip("Level number on the badge (top-left).")]
        private Text levelBadgeText;

        private int _shownBadge = -1;

        public HudTargetFrame TargetFrame => targetFrame;
        public RectTransform MinimapSlot => minimapSlot;
        public HudMinimap Minimap => minimap;
        public HudBossBar BossBar => bossBar;
        public HudNotifications Notifications => notifications;
        public PotionQuickSlot PotionSlot(int index) => index >= 0 && index < potionSlots.Length ? potionSlots[index] : null;

        protected override void OnBind()
        {
            Listen(inventoryButton, Ui.OpenInventory);
            Listen(pauseButton, Ui.OpenPause);
            Listen(vendorButton, Ui.OpenVendor);
            foreach (var view in combatSlots)
                if (view != null) view.Bind(Ui);
            if (targetFrame != null) targetFrame.Bind(Ui);
            if (minimap != null) minimap.Bind(Ui);
            if (bossBar != null) bossBar.Bind(Ui);
            foreach (var potion in potionSlots)
                if (potion != null) potion.Bind(Ui);
            if (notifications != null) notifications.Bind(Ui);
        }

        protected override void OnShown()
        {
            // Back from the menus (new game, loaded game): the current values are the baseline, not news.
            foreach (var view in combatSlots)
                if (view != null) view.ResetFeedback();
            if (notifications == null) return;
            notifications.HideAll();
            notifications.ResetBaseline();
        }

        /// <summary>A combat slot key was pressed (feedback only; Player &amp; Combat uses the slot).</summary>
        public void NotifySlotKey(int slot)
        {
            if (slot >= 0 && slot < combatSlots.Length && combatSlots[slot] != null) combatSlots[slot].NotifyKeyPressed();
        }

        /// <summary>A potion key was pressed: the quick slot flashes (Player &amp; Combat drinks the potion).</summary>
        public void FlashPotion(int index)
        {
            var potion = PotionSlot(index);
            if (potion != null) potion.Flash();
        }

        public override void Refresh()
        {
            if (vendorButton != null) vendorButton.gameObject.SetActive(Ui.ShowVendorButton);
            RefreshVitals();
            RefreshProgression();
            RefreshObjective();
            RefreshGold();
            RefreshPotions();
            if (minimap != null) minimap.Refresh();
            if (bossBar != null) bossBar.Refresh();
        }

        public void RefreshVitals()
        {
            var player = Ui.Player;
            if (player == null)
            {
                if (healthBar != null) healthBar.SetFraction(0f, "-");
                if (manaBar != null) manaBar.SetFraction(0f, "-");
                return;
            }

            var vitals = player.Vitals;
            if (healthBar != null) healthBar.Set(vitals.Health, vitals.MaxHealth);
            if (manaBar != null) manaBar.Set(vitals.Mana, vitals.MaxMana);
        }

        public void RefreshProgression()
        {
            var progression = Ui.Progression;
            if (progression == null)
            {
                if (levelText != null) levelText.text = string.Empty;
                if (xpBar != null) xpBar.SetFraction(0f, string.Empty);
                return;
            }

            var snapshot = progression.Snapshot;
            if (levelText != null) levelText.text = F("ui.hud.level", "Level {0}", snapshot.Level);
            if (levelBadgeText != null && snapshot.Level != _shownBadge)
            {
                _shownBadge = snapshot.Level;
                levelBadgeText.text = UINumbers.Get(snapshot.Level);
            }

            if (xpBar == null) return;

            if (snapshot.IsMaxLevel) xpBar.SetFraction(1f, L("ui.hud.xp_max", "Max level"));
            else xpBar.SetFraction((float)snapshot.Xp / snapshot.XpToNextLevel,
                F("ui.hud.xp", "XP {0} / {1}", snapshot.Xp, snapshot.XpToNextLevel));
        }

        public void RefreshObjective()
        {
            if (objectiveText == null) return;
            var world = Ui.World;
            var objective = world != null ? world.CurrentObjective : default;
            if (!objective.HasObjective)
            {
                objectiveText.text = L("ui.hud.no_objective", "Explore the village");
                return;
            }

            var text = L(objective.TextKey, objective.TextKey);
            objectiveText.text = objective.Required > 0
                ? $"{text}  <color=#FFD98A>{objective.Current}/{objective.Required}</color>"
                : text;
        }

        public void RefreshGold()
        {
            if (goldText != null) goldText.text = UINumbers.Get(Ui.Inventory != null ? Ui.Inventory.Gold : 0);
            RefreshPotions();
        }

        public void RefreshPotions()
        {
            foreach (var potion in potionSlots)
                if (potion != null) potion.Refresh();
        }
    }
}

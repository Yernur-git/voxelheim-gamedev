using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Voxelheim.Core;
using Voxelheim.Items;

namespace Voxelheim.UI
{
    /// <summary>Inventory tabs: every bag item, or one category; spells are the known spells (they do not use bag slots).</summary>
    public enum InventoryCategory
    {
        All = 0,
        Weapons = 1,
        Resources = 2,
        Potions = 3,
        Spells = 4,
    }

    /// <summary>The three pages of the inventory window.</summary>
    public enum InventoryPage
    {
        Items = 0,
        Character = 1,
        Progression = 2,
    }

    /// <summary>
    /// Compact inventory window with three pages. The equipment strip on the left is always visible: the weapon slot (the
    /// only equipment there is) and the two active combat slots (<see cref="ICombatSlots"/>), so drag and drop works from
    /// every page.
    /// Items: category filter, the item grid (pixel icons, stack counts, rarity colour) and the details of the selected
    /// item with a comparison against the equipped weapon (damage / type / range / speed) and Equip / Use / Drop /
    /// To slot 1 / To slot 2. A weapon or spell goes into a combat slot by drag and drop on PC, or by selecting it and
    /// tapping the slot on a touch screen (the "To slot" buttons work everywhere).
    /// Character: rotatable 3D hero, HP, MP, physical / magic power, defense, speed and the race traits.
    /// Progression: level, XP and XP to the next level, the race bonuses, the stat gains from levels so far and the level
    /// curve (baked from Progression's level table by the builder). No skill tree.
    /// </summary>
    public sealed class InventoryScreen : UIScreen
    {
        [SerializeField, Tooltip("Grid cells; they show the entries of the selected category.")]
        private ItemSlotView[] slots = new ItemSlotView[0];
        [SerializeField] private ItemSlotView weaponSlot;
        [SerializeField] private Text weaponName;
        [SerializeField] private Text slotsText;
        [SerializeField] private Text goldText;
        [SerializeField] private Text emptyText;
        [SerializeField] private Image detailIcon;
        [SerializeField] private Text detailName;
        [SerializeField] private Text detailCategory;
        [SerializeField] private Text detailBody;
        [SerializeField] private Button equipButton;
        [SerializeField] private Text equipButtonText;
        [SerializeField] private Button useButton;
        [SerializeField] private Button closeButton;

        [Header("Categories")]
        [SerializeField, Tooltip("One per InventoryCategory, in enum order.")]
        private Button[] categoryTabs = new Button[0];
        [SerializeField] private GameObject[] categorySelected = new GameObject[0];

        [Header("Character")]
        [SerializeField] private CharacterPreview preview;
        [SerializeField] private Text levelText;
        [SerializeField] private Text statNames;
        [SerializeField] private Text statValues;

        [Header("Combat slots")]
        [SerializeField, Tooltip("The two active combat slots (show what is assigned; tap assigns the selection).")]
        private ItemSlotView[] combatSlotViews = new ItemSlotView[0];
        [SerializeField, Tooltip("\"To slot 1\" / \"To slot 2\": put the selected weapon or spell into that slot.")]
        private Button[] assignButtons = new Button[0];
        [SerializeField] private Text[] assignButtonTexts = new Text[0];
        [SerializeField] private Text assignHint;
        [SerializeField] private Image dragGhost;

        [Header("Pages")]
        [SerializeField] private Button[] pageTabs = new Button[0];
        [SerializeField] private GameObject[] pageSelected = new GameObject[0];
        [SerializeField] private GameObject[] pages = new GameObject[0];

        [Header("Items page")]
        [SerializeField] private Button dropButton;
        [SerializeField] private Text dropButtonText;
        [SerializeField] private Image detailRarity;
        [SerializeField, Tooltip("Comparison with the equipped weapon (weapons only).")]
        private Text detailCompare;

        [Header("Character page")]
        [SerializeField] private Text traitsText;

        [Header("Progression page")]
        [SerializeField] private Text progressLevel;
        [SerializeField] private UIBar progressXp;
        [SerializeField] private Text progressToNext;
        [SerializeField] private Text progressBonuses;
        [SerializeField] private Text progressGainNames;
        [SerializeField] private Text progressGainValues;
        [SerializeField, Tooltip("XP needed for each level (from Progression's LevelTable, baked by the UI builder).")]
        private int[] levelCurve = new int[0];
        [SerializeField, Tooltip("One bar per level step of the curve.")]
        private Image[] curveBars = new Image[0];
        [SerializeField] private Text[] curveLabels = new Text[0];
        [SerializeField] private float curveHeight = 120f;

        private readonly StringBuilder _builder = new StringBuilder();
        private readonly List<Entry> _entries = new List<Entry>();
        private IReadOnlyList<ItemStack> _items = new List<ItemStack>();
        private InventoryCategory _category = InventoryCategory.All;
        private int _selectedIndex = -1;
        private string _selectedId;
        private bool _weaponSlotSelected;
        private string _selectedSpellId;
        private string _dragId;
        private InventoryPage _page = InventoryPage.Items;
        private string _dropArmedId;
        private float _dropArmedUntil;

        private readonly struct Entry
        {
            public readonly int Item;
            public readonly string SpellId;

            public Entry(int item, string spellId)
            {
                Item = item;
                SpellId = spellId;
            }
        }

        public InventoryCategory Category => _category;
        public string SelectedId => _selectedSpellId ?? _selectedId;
        public bool IsDragging => _dragId != null;
        public InventoryPage Page => _page;
        public int[] LevelCurve => levelCurve;

        protected override void OnBind()
        {
            for (var i = 0; i < slots.Length; i++)
            {
                var index = i;
                if (slots[i] != null && slots[i].Button != null) slots[i].Button.onClick.AddListener(() => SelectCell(index));
            }

            if (weaponSlot != null && weaponSlot.Button != null) weaponSlot.Button.onClick.AddListener(SelectWeaponSlot);
            Listen(equipButton, Equip);
            Listen(useButton, Use);
            Listen(closeButton, Ui.CloseOverlay);
            Listen(dropButton, Drop);
            for (var i = 0; i < pageTabs.Length; i++)
            {
                var page = (InventoryPage)i;
                Listen(pageTabs[i], () => ShowPage(page));
            }

            for (var i = 0; i < categoryTabs.Length; i++)
            {
                var category = (InventoryCategory)i;
                Listen(categoryTabs[i], () => ShowCategory(category));
            }

            for (var i = 0; i < combatSlotViews.Length; i++)
            {
                var index = i;
                if (combatSlotViews[i] != null && combatSlotViews[i].Button != null) combatSlotViews[i].Button.onClick.AddListener(() => TapCombatSlot(index));
            }

            for (var i = 0; i < assignButtons.Length; i++)
            {
                var index = i;
                Listen(assignButtons[i], () => Assign(index));
            }

            if (dragGhost != null) dragGhost.gameObject.SetActive(false);
        }

        protected override void OnShown()
        {
            if (preview != null) preview.Rotate(0f);
            _dropArmedId = null;
        }

        public void ShowPage(InventoryPage page)
        {
            _page = page;
            Refresh();
        }

        // ---- categories and grid ------------------------------------------------------------------

        public void ShowCategory(InventoryCategory category)
        {
            _category = category;
            Refresh();
        }

        /// <summary>Grid cell that shows <paramref name="id"/> (item or spell) in the current category, or -1.</summary>
        public int CellOf(string id)
        {
            BuildEntries();
            for (var i = 0; i < _entries.Count && i < slots.Length; i++)
            {
                var e = _entries[i];
                if (e.SpellId != null ? e.SpellId == id : _items[e.Item].ItemId == id) return i;
            }

            return -1;
        }

        private void BuildEntries()
        {
            _items = Ui.Inventory != null ? Ui.Inventory.Items : new List<ItemStack>();
            _entries.Clear();
            if (_category == InventoryCategory.Spells)
            {
                var known = Ui.CombatSlots != null ? Ui.CombatSlots.KnownSpellIds : null;
                if (known != null)
                    foreach (var id in known) _entries.Add(new Entry(-1, id));
                return;
            }

            for (var i = 0; i < _items.Count; i++)
            {
                if (InCategory(_items[i].ItemId)) _entries.Add(new Entry(i, null));
            }
        }

        private bool InCategory(string itemId)
        {
            if (_category == InventoryCategory.All) return true;
            if (!Ui.TryGetItem(itemId, out var definition)) return false;
            switch (_category)
            {
                case InventoryCategory.Weapons: return definition.Category == ItemCategory.Weapon;
                case InventoryCategory.Potions: return definition.Category == ItemCategory.Consumable;
                case InventoryCategory.Resources: return definition.Category == ItemCategory.Resource;
                default: return false;
            }
        }

        private void SelectCell(int cell)
        {
            BuildEntries();
            if (cell >= _entries.Count) return;
            var entry = _entries[cell];
            if (entry.SpellId != null)
            {
                ClearSelection();
                _selectedSpellId = entry.SpellId;
            }
            else
            {
                _selectedIndex = entry.Item;
                _selectedId = _items[entry.Item].ItemId;
                _weaponSlotSelected = false;
                _selectedSpellId = null;
            }

            Refresh();
        }

        // ---- combat slots ------------------------------------------------------------------------

        /// <summary>The selected weapon or spell that can go into a combat slot, or null.</summary>
        private string PendingAssignId()
        {
            var slotsApi = Ui.CombatSlots;
            if (slotsApi == null) return null;
            if (_selectedSpellId != null) return _selectedSpellId;
            return _selectedId != null && slotsApi.CanAssign(_selectedId) ? _selectedId : null;
        }

        /// <summary>Tap / click on a combat slot: assigns the pending selection, otherwise selects what the slot holds.</summary>
        public void TapCombatSlot(int slot)
        {
            var slotsApi = Ui.CombatSlots;
            if (slotsApi == null || slot >= slotsApi.Count) return;
            var pending = PendingAssignId();
            if (pending != null && slotsApi.GetState(slot).Id != pending)
            {
                AssignId(slot, pending);
                return;
            }

            SelectAssigned(slot);
        }

        private void SelectAssigned(int slot)
        {
            var slotsApi = Ui.CombatSlots;
            if (slotsApi == null) return;
            var state = slotsApi.GetState(slot);
            if (state.IsEmpty) return;
            if (state.Kind == CombatSlotKind.Spell)
            {
                ClearSelection();
                _selectedSpellId = state.Id;
                Refresh();
            }
            else Select(state.Id);
        }

        private void Assign(int slot)
        {
            var id = _selectedSpellId ?? _selectedId;
            if (id != null) AssignId(slot, id);
        }

        private void AssignId(int slot, string id)
        {
            var slotsApi = Ui.CombatSlots;
            if (slotsApi == null || id == null) return;
            if (slotsApi.TryAssign(slot, id))
                Ui.ShowMessage(F("ui.inventory.slot_assigned", "Slot {0}: {1}", slot + 1, DisplayName(id)), false);
            else Ui.ShowMessage(L("ui.inventory.slot_refused", "This cannot go into a combat slot."), true);
            Refresh();
        }

        private string DisplayName(string id)
        {
            var slotsApi = Ui.CombatSlots;
            if (slotsApi != null && slotsApi.TryGetSpellInfo(id, out var spell)) return L(spell.NameKey, id);
            return Ui.ItemName(id);
        }

        // ---- drag and drop (PC) --------------------------------------------------------------------

        /// <summary>Starts dragging the weapon or spell of a grid cell (cell -1: the equipped weapon). Off on touch screens.</summary>
        public bool BeginDrag(int cell, PointerEventData eventData)
        {
            if (UILayoutMode.IsTouch) return false;
            string id;
            if (cell < 0)
            {
                id = Ui.Inventory != null ? Ui.Inventory.EquippedWeaponId : null;
            }
            else
            {
                BuildEntries();
                if (cell >= _entries.Count) return false;
                var entry = _entries[cell];
                id = entry.SpellId ?? _items[entry.Item].ItemId;
            }

            if (string.IsNullOrEmpty(id) || !IsDraggable(id)) return false;
            _dragId = id;
            if (cell >= 0) SelectCell(cell);
            else SelectWeaponSlot();
            if (dragGhost != null)
            {
                dragGhost.sprite = IconOf(id);
                dragGhost.enabled = dragGhost.sprite != null;
                dragGhost.gameObject.SetActive(true);
                dragGhost.transform.SetAsLastSibling();
                MoveDrag(eventData);
            }

            return true;
        }

        public void MoveDrag(PointerEventData eventData)
        {
            if (dragGhost == null || eventData == null) return;
            var parent = (RectTransform)dragGhost.transform.parent;
            var canvas = dragGhost.canvas != null ? dragGhost.canvas.rootCanvas : null; // the window has its own nested canvas
            var uiCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, eventData.position, uiCamera, out var local))
                dragGhost.rectTransform.anchoredPosition = local;
        }

        public void EndDrag()
        {
            _dragId = null;
            if (dragGhost != null) dragGhost.gameObject.SetActive(false);
        }

        /// <summary>Drop of the dragged weapon or spell on a combat slot (assign) or on the weapon slot (equip).</summary>
        public void Drop(InventoryDropTarget.Kind kind, int slot)
        {
            var id = _dragId;
            if (id == null) return;
            if (kind == InventoryDropTarget.Kind.CombatSlot) AssignId(slot, id);
            else if (IsWeapon(id) && Ui.Inventory != null && Ui.Inventory.EquippedWeaponId != id)
            {
                _selectedId = id;
                Equip();
            }
        }

        private bool IsDraggable(string id)
        {
            var slotsApi = Ui.CombatSlots;
            if (slotsApi != null && slotsApi.TryGetSpellInfo(id, out _)) return true;
            return IsWeapon(id);
        }

        private bool IsWeapon(string id) => Ui.TryGetItem(id, out var definition) && definition.Category == ItemCategory.Weapon;

        private Sprite IconOf(string id)
        {
            var slotsApi = Ui.CombatSlots;
            if (slotsApi != null && slotsApi.TryGetSpellInfo(id, out var spell)) return spell.Icon;
            return Ui.ItemIcon(id);
        }

        // ---- selection -----------------------------------------------------------------------------

        /// <summary>Selects the first bag stack of an item (or the weapon slot if it is equipped).</summary>
        public void Select(string itemId)
        {
            _items = Ui.Inventory != null ? Ui.Inventory.Items : new List<ItemStack>();
            for (var i = 0; i < _items.Count; i++)
            {
                if (_items[i].ItemId != itemId) continue;
                _selectedIndex = i;
                _selectedId = itemId;
                _weaponSlotSelected = false;
                _selectedSpellId = null;
                Refresh();
                return;
            }

            if (Ui.Inventory != null && Ui.Inventory.EquippedWeaponId == itemId) SelectWeaponSlot();
        }

        private void SelectWeaponSlot()
        {
            if (Ui.Inventory == null || string.IsNullOrEmpty(Ui.Inventory.EquippedWeaponId)) return;
            _weaponSlotSelected = true;
            _selectedIndex = -1;
            _selectedId = Ui.Inventory.EquippedWeaponId;
            _selectedSpellId = null;
            Refresh();
        }

        // ---- refresh -------------------------------------------------------------------------------

        public override void Refresh()
        {
            var inventory = Ui.Inventory;
            BuildEntries();
            ValidateSelection(inventory);

            for (var i = 0; i < slots.Length; i++)
            {
                if (slots[i] == null) continue;
                if (i >= _entries.Count)
                {
                    slots[i].Clear();
                    continue;
                }

                var entry = _entries[i];
                if (entry.SpellId != null)
                {
                    var icon = Ui.CombatSlots != null && Ui.CombatSlots.TryGetSpellInfo(entry.SpellId, out var info) ? info.Icon : null;
                    slots[i].Show(icon, 1, _selectedSpellId == entry.SpellId);
                    slots[i].SetRarity(ItemRarity.Rare);
                }
                else
                {
                    var stack = _items[entry.Item];
                    slots[i].Show(Ui.ItemIcon(stack.ItemId), stack.Quantity, _selectedSpellId == null && !_weaponSlotSelected && entry.Item == _selectedIndex);
                    slots[i].SetRarity(Ui.TryGetItem(stack.ItemId, out var itemDefinition) ? ItemRarities.Of(itemDefinition) : ItemRarity.Common);
                }
            }

            for (var i = 0; i < pages.Length; i++)
                if (pages[i] != null) pages[i].SetActive(i == (int)_page);
            for (var i = 0; i < pageSelected.Length; i++)
                if (pageSelected[i] != null) pageSelected[i].SetActive(i == (int)_page);

            for (var i = 0; i < categoryTabs.Length; i++)
            {
                var selected = i == (int)_category;
                if (i < categorySelected.Length && categorySelected[i] != null) categorySelected[i].SetActive(selected);
            }

            if (emptyText != null)
            {
                emptyText.gameObject.SetActive(_entries.Count == 0);
                emptyText.text = L("ui.inventory.empty_category", "Nothing here yet");
            }

            var equipped = inventory?.EquippedWeaponId;
            if (weaponSlot != null)
            {
                if (string.IsNullOrEmpty(equipped)) weaponSlot.Clear();
                else
                {
                    weaponSlot.Show(Ui.ItemIcon(equipped), 1, _weaponSlotSelected);
                    weaponSlot.SetRarity(Ui.TryGetItem(equipped, out var equippedDefinition) ? ItemRarities.Of(equippedDefinition) : ItemRarity.Common);
                }
            }

            if (weaponName != null)
                weaponName.text = string.IsNullOrEmpty(equipped) ? L("ui.inventory.no_weapon", "No weapon") : Ui.ItemName(equipped);

            RefreshCombatSlots();
            RefreshCharacter(equipped);
            RefreshProgressionPage();
            if (slotsText != null) slotsText.text = F("ui.inventory.slots", "Slots {0} / {1}", _items.Count, InventoryModel.DefaultSlotCount);
            if (goldText != null) goldText.text = inventory != null ? inventory.Gold.ToString() : "0";
            if (assignHint != null)
                assignHint.text = UILayoutMode.IsTouch
                    ? L("ui.inventory.tap_hint", "Select a weapon or spell, then tap a slot")
                    : L("ui.inventory.drag_hint", "Drag a weapon or spell onto a slot");
            RefreshDetails(inventory);
        }

        private void RefreshCharacter(string equipped)
        {
            if (preview != null && Ui.Player != null) preview.Show(Ui.Player.Root, equipped);

            var progression = Ui.Progression;
            if (levelText != null)
                levelText.text = progression != null ? F("ui.hud.level", "Level {0}", progression.Snapshot.Level) : string.Empty;
            if (statNames == null || statValues == null) return;

            var vitals = Ui.Player != null ? Ui.Player.Vitals : default;
            var hasStats = progression != null;
            var stats = hasStats ? progression.CurrentStats : default;
            _builder.Clear();
            _builder.Append(L("ui.stat.health", "Health")).Append('\n')
                .Append(L("ui.stat.mana", "Mana")).Append('\n')
                .Append(L("ui.stat.physical", "Strength")).Append('\n')
                .Append(L("ui.stat.magic", "Magic")).Append('\n')
                .Append(L("ui.stat.defense", "Defense")).Append('\n')
                .Append(L("ui.stat.speed", "Speed"));
            statNames.text = _builder.ToString();

            _builder.Clear();
            _builder.Append(Mathf.CeilToInt(vitals.Health)).Append(" / ").Append(Mathf.CeilToInt(vitals.MaxHealth)).Append('\n')
                .Append(Mathf.CeilToInt(vitals.Mana)).Append(" / ").Append(Mathf.CeilToInt(vitals.MaxMana)).Append('\n')
                .Append(hasStats ? Number(stats.PhysicalPower) : "-").Append('\n')
                .Append(hasStats ? Number(stats.MagicPower) : "-").Append('\n')
                .Append(hasStats ? Number(stats.Defense) : "-").Append('\n')
                .Append(hasStats ? Mathf.RoundToInt(stats.MoveSpeedMultiplier * 100f) + "%" : "-");
            statValues.text = _builder.ToString();

            if (traitsText != null) traitsText.text = hasStats ? RaceTraits(stats) : string.Empty;
        }

        /// <summary>The race damage bonuses as coloured lines, or the "universal" trait.</summary>
        private string RaceTraits(in CharacterStats stats)
        {
            _builder.Clear();
            Bonus("ui.race.bonus_physical", "Physical damage: {0}", stats.PhysicalDamageBonus);
            Bonus("ui.race.bonus_magic", "Magic damage: {0}", stats.MagicDamageBonus);
            if (_builder.Length == 0) _builder.Append(L("ui.race.trait_universal", "Universal: equally good with weapons and magic"));
            return _builder.ToString().TrimEnd('\n');
        }

        private void Bonus(string key, string fallback, float bonus)
        {
            var text = RaceSelectScreen.BonusText(bonus);
            if (text == null) return;
            var colour = bonus > 0f ? "#7DC24A" : "#E0563A";
            _builder.Append(F(key, fallback, $"<color={colour}>{text}</color>")).Append('\n');
        }

        // ---- progression page ----------------------------------------------------------------------

        private void RefreshProgressionPage()
        {
            var progression = Ui.Progression;
            if (progression == null)
            {
                if (progressLevel != null) progressLevel.text = string.Empty;
                if (progressToNext != null) progressToNext.text = string.Empty;
                if (progressBonuses != null) progressBonuses.text = string.Empty;
                if (progressGainNames != null) progressGainNames.text = string.Empty;
                if (progressGainValues != null) progressGainValues.text = string.Empty;
                if (progressXp != null) progressXp.SetFraction(0f, string.Empty);
                RefreshCurve(0);
                return;
            }

            var snapshot = progression.Snapshot;
            var stats = progression.CurrentStats;
            if (progressLevel != null) progressLevel.text = F("ui.hud.level", "Level {0}", snapshot.Level);
            if (progressXp != null)
            {
                if (snapshot.IsMaxLevel) progressXp.SetFraction(1f, L("ui.hud.xp_max", "Max level"));
                else progressXp.SetFraction(snapshot.XpToNextLevel > 0 ? (float)snapshot.Xp / snapshot.XpToNextLevel : 0f,
                    F("ui.hud.xp", "XP {0} / {1}", snapshot.Xp, snapshot.XpToNextLevel));
            }

            if (progressToNext != null)
                progressToNext.text = snapshot.IsMaxLevel
                    ? L("ui.progress.max_reached", "The highest level is reached.")
                    : F("ui.progress.to_next", "{0} XP to level {1}", Mathf.Max(0, snapshot.XpToNextLevel - snapshot.Xp), snapshot.Level + 1);
            if (progressBonuses != null) progressBonuses.text = RaceTraits(stats);

            // Gains so far: current stats minus the race's base stats (what the levels added).
            var baseStats = stats;
            var races = progression.Races;
            for (var i = 0; races != null && i < races.Count; i++)
                if (races[i].RaceId == snapshot.RaceId) baseStats = races[i].BaseStats;
            if (progressGainNames != null)
            {
                _builder.Clear();
                _builder.Append(L("ui.stat.health", "Health")).Append('\n')
                    .Append(L("ui.stat.mana", "Mana")).Append('\n')
                    .Append(L("ui.stat.physical", "Strength")).Append('\n')
                    .Append(L("ui.stat.magic", "Magic")).Append('\n')
                    .Append(L("ui.stat.defense", "Defense"));
                progressGainNames.text = _builder.ToString();
            }

            if (progressGainValues != null)
            {
                _builder.Clear();
                Gain(stats.MaxHealth - baseStats.MaxHealth);
                Gain(stats.MaxMana - baseStats.MaxMana);
                Gain(stats.PhysicalPower - baseStats.PhysicalPower);
                Gain(stats.MagicPower - baseStats.MagicPower);
                Gain(stats.Defense - baseStats.Defense);
                progressGainValues.text = _builder.ToString().TrimEnd('\n');
            }

            RefreshCurve(snapshot.Level);
        }

        private void Gain(float value)
        {
            var rounded = Mathf.RoundToInt(value);
            _builder.Append(rounded > 0 ? "<color=#7DC24A>+" : "<color=#B9A68A>").Append(rounded > 0 ? rounded : 0).Append("</color>\n");
        }

        /// <summary>One bar per level step (height = XP needed); reached steps gold, the current one bright, the rest dim.</summary>
        private void RefreshCurve(int level)
        {
            var max = 1;
            foreach (var xp in levelCurve) max = Mathf.Max(max, xp);
            for (var i = 0; i < curveBars.Length; i++)
            {
                var bar = curveBars[i];
                if (bar == null) continue;
                var shown = i < levelCurve.Length;
                bar.gameObject.SetActive(shown);
                if (!shown) continue;
                var rt = bar.rectTransform;
                rt.sizeDelta = new Vector2(rt.sizeDelta.x, Mathf.Max(6f, curveHeight * levelCurve[i] / max));
                var step = i + 1; // the bar of level step "step -> step + 1"
                bar.color = step < level ? UIPalette.GoldToken : step == level ? UIPalette.GoldLight : UIPalette.Frame;
                if (i < curveLabels.Length && curveLabels[i] != null)
                {
                    curveLabels[i].text = UINumbers.Get(step + 1);
                    curveLabels[i].color = step < level ? UIPalette.Accent : step == level ? UIPalette.Text : UIPalette.TextMuted;
                }
            }
        }

        private void RefreshCombatSlots()
        {
            var slotsApi = Ui.CombatSlots;
            for (var i = 0; i < combatSlotViews.Length; i++)
            {
                if (combatSlotViews[i] == null) continue;
                var state = slotsApi != null && i < slotsApi.Count ? slotsApi.GetState(i) : default;
                if (state.IsEmpty) combatSlotViews[i].Clear();
                else combatSlotViews[i].Show(SlotIcon(state), 1, false);
            }
        }

        private Sprite SlotIcon(in CombatSlotState state) => state.Kind == CombatSlotKind.Spell ? state.Icon : Ui.ItemIcon(state.Id);

        private void RefreshAssignButtons(string id, bool assignable)
        {
            var slotsApi = Ui.CombatSlots;
            for (var i = 0; i < assignButtons.Length; i++)
            {
                if (assignButtons[i] == null) continue;
                var show = slotsApi != null && assignable && i < slotsApi.Count;
                assignButtons[i].gameObject.SetActive(show);
                if (!show) continue;
                var already = slotsApi.GetState(i).Id == id;
                SetInteractable(assignButtons[i], !already);
                if (i < assignButtonTexts.Length && assignButtonTexts[i] != null)
                    assignButtonTexts[i].text = already
                        ? F("ui.inventory.in_slot", "In slot {0}", i + 1)
                        : F("ui.inventory.to_slot", "To slot {0}", i + 1);
            }
        }

        private void RefreshSpellDetails()
        {
            var slotsApi = Ui.CombatSlots;
            if (slotsApi == null || !slotsApi.TryGetSpellInfo(_selectedSpellId, out var spell))
            {
                _selectedSpellId = null;
                return;
            }

            if (detailIcon != null)
            {
                detailIcon.sprite = spell.Icon;
                detailIcon.enabled = spell.Icon != null;
            }

            if (detailName != null) detailName.text = L(spell.NameKey, spell.Id);
            if (detailCategory != null) detailCategory.text = L("ui.item.category_spell", "Spell");
            if (detailBody != null)
            {
                _builder.Clear();
                var descKey = spell.NameKey != null && spell.NameKey.EndsWith(".name") ? spell.NameKey.Substring(0, spell.NameKey.Length - 5) + ".desc" : null;
                if (descKey != null) _builder.Append(L(descKey, string.Empty)).Append("\n\n");
                _builder.Append(F("ui.spell.mana_cost", "Mana: {0}", spell.ManaCost)).Append('\n');
                _builder.Append(F("ui.spell.cooldown", "Cooldown: {0} s", Number(spell.CooldownDuration)));
                detailBody.text = _builder.ToString();
            }

            if (equipButton != null) equipButton.gameObject.SetActive(false);
            if (useButton != null) useButton.gameObject.SetActive(false);
            RefreshAssignButtons(spell.Id, true);
        }

        private void ValidateSelection(IInventory inventory)
        {
            if (_selectedSpellId != null) return; // spells do not live in the bag
            if (_weaponSlotSelected)
            {
                if (inventory == null || inventory.EquippedWeaponId != _selectedId) ClearSelection();
                return;
            }

            if (_selectedIndex >= 0 && _selectedIndex < _items.Count && _items[_selectedIndex].ItemId == _selectedId) return;

            // The stack moved (sold, used, equipped): follow the item, or drop the selection.
            _selectedIndex = -1;
            for (var i = 0; i < _items.Count; i++)
            {
                if (_items[i].ItemId == _selectedId)
                {
                    _selectedIndex = i;
                    return;
                }
            }

            if (_selectedId != null && inventory != null && inventory.EquippedWeaponId == _selectedId) _weaponSlotSelected = true;
            else ClearSelection();
        }

        private void ClearSelection()
        {
            _selectedIndex = -1;
            _selectedId = null;
            _weaponSlotSelected = false;
            _selectedSpellId = null;
        }

        private void RefreshDetails(IInventory inventory)
        {
            if (_selectedSpellId != null)
            {
                RefreshSpellDetails();
                if (_selectedSpellId != null) return;
            }

            ItemDefinition definition = null;
            var hasItem = _selectedId != null && Ui.TryGetItem(_selectedId, out definition);
            RefreshAssignButtons(_selectedId, hasItem && definition.Category == ItemCategory.Weapon && Ui.CombatSlots != null && Ui.CombatSlots.CanAssign(_selectedId));

            if (detailCompare != null) detailCompare.text = string.Empty;
            if (detailRarity != null) detailRarity.enabled = hasItem;
            if (dropButton != null) dropButton.gameObject.SetActive(hasItem && !_weaponSlotSelected);
            if (!hasItem)
            {
                if (detailIcon != null) detailIcon.enabled = false;
                if (detailName != null) detailName.text = string.Empty;
                if (detailCategory != null) detailCategory.text = string.Empty;
                if (detailBody != null) detailBody.text = L("ui.inventory.select_hint", "Select an item to see its details.");
                if (equipButton != null) equipButton.gameObject.SetActive(false);
                if (useButton != null) useButton.gameObject.SetActive(false);
                return;
            }

            if (detailIcon != null)
            {
                detailIcon.sprite = definition.Icon;
                detailIcon.enabled = definition.Icon != null;
            }

            var rarity = ItemRarities.Of(definition);
            if (detailName != null)
            {
                detailName.text = L(definition.NameKey, definition.DefaultName);
                detailName.color = rarity == ItemRarity.Common ? UIPalette.Text : UIPalette.Rarity(rarity);
            }

            if (detailRarity != null) detailRarity.color = UIPalette.Rarity(rarity);
            if (detailCategory != null)
                detailCategory.text = F("ui.item.rarity_category", "{0} · {1}", L(ItemRarities.NameKey(rarity), ItemRarities.DefaultName(rarity)),
                    CategoryName(definition.Category));
            if (detailCompare != null) detailCompare.text = Compare(definition, inventory);
            if (dropButtonText != null)
                dropButtonText.text = _dropArmedId == _selectedId && Time.unscaledTime < _dropArmedUntil
                    ? L("ui.inventory.drop_confirm", "Drop all?")
                    : L("ui.inventory.drop", "Drop");

            var quantity = _weaponSlotSelected ? 1 : inventory?.GetCount(_selectedId) ?? 0;
            if (detailBody != null) detailBody.text = Describe(definition, quantity);

            var isWeapon = definition.Category == ItemCategory.Weapon;
            var isEquipped = _weaponSlotSelected || (inventory != null && inventory.EquippedWeaponId == _selectedId && quantity == 0);
            if (equipButton != null)
            {
                equipButton.gameObject.SetActive(isWeapon);
                SetInteractable(equipButton, isWeapon && !isEquipped);
                if (equipButtonText != null)
                {
                    equipButtonText.text = isEquipped ? L("ui.inventory.equipped", "Equipped") : L("ui.inventory.equip", "Equip");
                }
            }

            if (useButton != null)
            {
                var consumable = definition.Category == ItemCategory.Consumable;
                useButton.gameObject.SetActive(consumable);
                SetInteractable(useButton, consumable && quantity > 0);
            }
        }

        /// <summary>
        /// A weapon in the bag against the equipped one: damage, damage type, range and attack speed with coloured deltas
        /// (green better, red worse). Empty for other items or when nothing is equipped.
        /// </summary>
        private string Compare(ItemDefinition definition, IInventory inventory)
        {
            if (definition.Category != ItemCategory.Weapon || inventory == null || _weaponSlotSelected) return string.Empty;
            if (!inventory.TryGetEquippedWeapon(out var current) || current.ItemId == definition.Id) return string.Empty;
            var next = definition.Weapon;
            _builder.Clear();
            _builder.Append("<color=#B9A68A>").Append(F("ui.inventory.compare_with", "Compared with {0}:", Ui.ItemName(current.ItemId)))
                .Append("</color>\n");
            Delta(L("ui.item.compare_damage", "Damage"), next.BaseDamage, current.BaseDamage, true);
            if (next.DamageType != current.DamageType)
                _builder.Append(L("ui.item.compare_type", "Type")).Append(": <color=#FFD98A>").Append(DamageTypeName(current.DamageType))
                    .Append(" → ").Append(DamageTypeName(next.DamageType)).Append("</color>\n");
            Delta(L("ui.item.compare_range", "Range"), next.Range, current.Range, true);
            // Attack speed: a shorter delay is better.
            Delta(L("ui.item.compare_delay", "Attack delay"), next.Cooldown, current.Cooldown, false);
            return _builder.ToString().TrimEnd('\n');
        }

        private void Delta(string label, float next, float current, bool higherIsBetter)
        {
            var d = next - current;
            _builder.Append(label).Append(": ").Append(Number(current)).Append(" → ").Append(Number(next));
            if (Mathf.Abs(d) < 0.005f)
            {
                _builder.Append('\n');
                return;
            }

            var better = higherIsBetter ? d > 0f : d < 0f;
            _builder.Append(better ? "  <color=#7DC24A>" : "  <color=#E0563A>").Append(d > 0f ? "+" : "−").Append(Number(Mathf.Abs(d))).Append("</color>\n");
        }

        private string DamageTypeName(DamageType type) =>
            type == DamageType.Magic ? L("ui.item.damage_magic", "magic") : L("ui.item.damage_physical", "physical");

        /// <summary>
        /// Drop: the first press arms it ("Drop all?" for 3 s), the second removes the whole stack from the bag
        /// (<see cref="IInventory.TryRemove"/>). The equipped weapon cannot be dropped.
        /// </summary>
        private void Drop()
        {
            var inventory = Ui.Inventory;
            if (inventory == null || _selectedId == null || _weaponSlotSelected) return;
            if (_dropArmedId != _selectedId || Time.unscaledTime >= _dropArmedUntil)
            {
                _dropArmedId = _selectedId;
                _dropArmedUntil = Time.unscaledTime + 3f;
                Refresh();
                return;
            }

            var id = _selectedId;
            var count = inventory.GetCount(id);
            _dropArmedId = null;
            var result = count > 0 ? inventory.TryRemove(id, count) : InventoryResult.NotEnoughItems;
            if (result == InventoryResult.Success) Ui.ShowMessage(F("ui.inventory.dropped", "Dropped: {0} ×{1}", Ui.ItemName(id), count), false);
            else Ui.ShowMessage(Ui.ResultMessage(result), true);
            Refresh();
        }

        private string CategoryName(ItemCategory category)
        {
            switch (category)
            {
                case ItemCategory.Weapon: return L("ui.item.category_weapon", "Weapon");
                case ItemCategory.Consumable: return L("ui.item.category_consumable", "Potion");
                default: return L("ui.item.category_resource", "Resource");
            }
        }

        private string Describe(ItemDefinition definition, int quantity)
        {
            _builder.Clear();
            _builder.Append(L(definition.DescriptionKey, string.Empty)).Append("\n\n");

            if (definition.Category == ItemCategory.Weapon)
            {
                var weapon = definition.Weapon;
                var type = weapon.DamageType == DamageType.Magic
                    ? L("ui.item.damage_magic", "magic")
                    : L("ui.item.damage_physical", "physical");
                _builder.Append(F("ui.item.damage", "Damage: {0} ({1})", Number(weapon.BaseDamage), type)).Append('\n');
                _builder.Append(F("ui.item.range", "Range: {0} m", Number(weapon.Range))).Append('\n');
                _builder.Append(F("ui.item.cooldown", "Attack delay: {0} s", Number(weapon.Cooldown))).Append('\n');
            }
            else if (definition.Category == ItemCategory.Consumable)
            {
                var effect = definition.Consumable;
                if (effect.RestoreHealth > 0f) _builder.Append(F("ui.item.restore_hp", "Restores {0} health", Number(effect.RestoreHealth))).Append('\n');
                if (effect.RestoreMana > 0f) _builder.Append(F("ui.item.restore_mp", "Restores {0} mana", Number(effect.RestoreMana))).Append('\n');
            }

            if (!_weaponSlotSelected) _builder.Append(F("ui.inventory.quantity", "Quantity: {0}", quantity)).Append('\n');
            if (definition.SellPrice > 0) _builder.Append(F("ui.item.sell_price", "Sell price: {0} gold", definition.SellPrice));
            return _builder.ToString().TrimEnd('\n');
        }

        private static string Number(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);

        private void Equip()
        {
            var inventory = Ui.Inventory;
            if (inventory == null || _selectedId == null) return;
            var id = _selectedId;
            var result = inventory.TryEquipWeapon(id);
            if (result == InventoryResult.Success)
            {
                Ui.ShowMessage(F("ui.inventory.equipped_msg", "Equipped: {0}", Ui.ItemName(id)), false);
                if (Application.isPlaying) SoundCues.Play(SoundCueIds.UiEquip);
                _selectedId = id;
                _weaponSlotSelected = true;
                _selectedIndex = -1;
            }
            else Ui.ShowMessage(Ui.ResultMessage(result), true);

            Refresh();
        }

        private void Use()
        {
            if (_selectedId == null) return;
            Ui.RequestUseConsumable(_selectedId);
            Refresh();
        }
    }
}

#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Voxelheim.Combat;
using Voxelheim.Core;
using Voxelheim.Player;
using Voxelheim.UI;
using Voxelheim.World;
using Object = UnityEngine.Object;

namespace Voxelheim.Game.PlayModeTests
{
    /// <summary>
    /// Defense videos 2 and 3 (only with VOXELHEIM_GAME_VIDEO).
    /// 2: the village HUD on PC (level and quest, minimap, hotbar), the elder's conversation and the new quest banner, a
    /// wood pickup toast; then the phone layout (2400 x 1080, virtual touchscreen, mobile controls): the joystick walks,
    /// the thumb buttons attack / cast / jump / roll against goblins (XP gain), the Interact button appears at the
    /// blacksmith and opens the trade.
    /// 3: the inventory — Items (grid, categories, details with the weapon comparison, Equip, PC drag and drop into a
    /// combat slot), Character (rotating 3D hero, stats, race traits), Progress; a level-up with its banner (XP granted
    /// through the progression API) and the Progress page after it; tap-to-assign on the phone layout.
    /// </summary>
    public partial class GameLoopPlayTests
    {
        [UnityTest, Timeout(1800000)]
        public IEnumerator Video02_hud_and_mobile_controls()
        {
            var root = VideoRootOrIgnore();
            yield return VideoSession(root, "02_hud_and_mobile_controls", "race.human", true, HudVideo);
        }

        [UnityTest, Timeout(1800000)]
        public IEnumerator Video03_inventory_and_progression()
        {
            var root = VideoRootOrIgnore();
            yield return VideoSession(root, "03_inventory_and_progression", "race.elf", true, InventoryVideo);
        }

        // ------------------------------------------------------------------ video 2

        private IEnumerator HudVideo()
        {
            StartRecording();
            Mark("Деревня: HUD — уровень и задание, мини-карта, панель боя");
            yield return Frames(60);
            Still("02_village_hud_pc");
            yield return Frames(30);

            Mark("Разговор со старостой → новое задание");
            var elder = Npc(WorldIds.Elder);
            yield return WalkTo(elder.transform.position, 2.2f, 25f);
            yield return FramesUntil(() => _focus.CurrentInteractable == elder, 60);
            yield return Press(GamepadButton.North);
            yield return Frames(20);
            Still("02_dialogue_elder");
            yield return AdvanceDialogue();
            yield return Frames(20);
            Still("02_quest_banner");
            yield return Frames(40);

            Mark("Сбор дерева: уведомление о подборе");
            var node = Object.FindObjectsByType<ResourceNode>().Where(n => n.Logic.ItemId == WorldIds.Wood && n.Logic.IsAvailable)
                .OrderBy(n => Flat(n.transform.position - _player.transform.position)).First();
            yield return WalkTo(node.transform.position, 1.4f, 30f);
            yield return FramesUntil(() => _focus.CurrentInteractable == node, 60);
            var wood = _inv.GetCount(WorldIds.Wood);
            yield return Press(GamepadButton.North);
            yield return Frames(18);
            if (node.Logic.IsAvailable && _focus.CurrentInteractable == node) yield return Press(GamepadButton.North);
            yield return Frames(15);
            Still("02_pickup_toast");
            Assert.Greater(_inv.GetCount(WorldIds.Wood), wood, "wood gathered");
            yield return Frames(45);

            // ---- the phone layout
            Assert.IsTrue(_world.TryGetSpawnPose(WorldIds.SpawnForestEdge, out var edge));
            var zone = Zone(WorldIds.SpawnForestEdge);
            yield return Place(edge.position - edge.forward * 14f, edge.position);
            yield return EnterPhoneLayout(2400, 1080);
            Mark("Телефон 2400×1080: сенсорное управление");
            yield return Frames(45);
            Still("02_phone_hud");

            Mark("Джойстик: герой идёт к опушке");
            yield return FramesUntil(() => zone.ActiveCount >= 1, 300);
            yield return TouchWalkTo(edge.position, 3f, 15f, () => Nearest(8f) != null);
            Mark("Кнопки атаки и магии: бой, опыт за победу");
            var xp = TotalXp();
            yield return Fight(30f, 2, FightInput.Touch, "02_phone_fight", true);
            if (_ui.State == UIState.Death)
            {
                Click(Field<Button>(Field<DeathScreen>(_ui, "deathScreen"), "retryButton"));
                yield return Frames(30);
            }

            Assert.AreEqual(UIState.Hud, _ui.State, "alive on the HUD after the touch fight");
            Log($"VIDEO touch fight XP {xp} -> {TotalXp()}");
            yield return Frames(20);
            Still("02_phone_after_fight");

            Mark("Прыжок и перекат кнопками");
            yield return TouchWalkTo(_player.transform.position - edge.forward * 6f, 0.8f, 1.2f);
            yield return TapButton("JumpButton", 3);
            yield return Frames(30);
            yield return TapButton("DodgeButton", 3);
            yield return Frames(30);

            Mark("Кнопка «Использовать» у кузнеца");
            var smith = Npc(WorldIds.Blacksmith);
            yield return Place(smith.transform.position + new Vector3(-6f, 0f, -6f), smith.transform.position);
            yield return Frames(15);
            yield return TouchWalkTo(smith.transform.position, 1.8f, 15f, () => _focus.CurrentInteractable == smith);
            yield return Frames(20);
            var interact = ThumbButton("InteractButton");
            Assert.IsTrue(interact.gameObject.activeInHierarchy, "the Interact button appears next to the blacksmith");
            Still("02_phone_interact_button");
            yield return TapButton("InteractButton", 3);
            yield return FramesUntil(() => _ui.State == UIState.Vendor, 30);
            Assert.AreEqual(UIState.Vendor, _ui.State, "the Interact button opened the trade");
            yield return Frames(60);
            Still("02_phone_vendor");
            _ui.CloseOverlay();
            yield return Frames(30);
        }

        // ------------------------------------------------------------------ video 3

        private IEnumerator InventoryVideo()
        {
            // What the hero carries by now (review setup): an axe and a staff to compare, some resources.
            Assert.AreEqual(InventoryResult.Success, _inv.TryAdd(CombatIds.Axe, 1));
            Assert.AreEqual(InventoryResult.Success, _inv.TryAdd(CombatIds.Staff, 1));
            Assert.AreEqual(InventoryResult.Success, _inv.TryAdd(WorldIds.Wood, 4));
            Assert.AreEqual(InventoryResult.Success, _inv.TryAdd(WorldIds.Stone, 3));
            Assert.AreEqual(InventoryResult.Success, _inv.TryAdd(CombatIds.ManaPotion, 1));
            yield return Frames(5);

            StartRecording();
            Mark("Инвентарь: предметы");
            yield return Frames(20);
            _ui.OpenInventory();
            yield return Frames(30);
            Assert.AreEqual(UIState.Inventory, _ui.State);
            var screen = Field<InventoryScreen>(_ui, "inventoryScreen");
            var tabs = Field<Button[]>(screen, "categoryTabs");
            var pages = Field<Button[]>(screen, "pageTabs");
            var cells = Field<ItemSlotView[]>(screen, "slots");
            Still("03_inventory_items");
            yield return Frames(20);

            Mark("Категории");
            foreach (var c in new[] { InventoryCategory.Weapons, InventoryCategory.Resources, InventoryCategory.Potions, InventoryCategory.Spells })
            {
                Click(tabs[(int)c]);
                yield return Frames(30);
            }

            Mark("Сравнение оружия с экипированным мечом");
            Click(tabs[(int)InventoryCategory.Weapons]);
            yield return Frames(15);
            Click(cells[screen.CellOf(CombatIds.Axe)].Button);
            yield return Frames(55);
            Still("03_compare_axe");
            Click(cells[screen.CellOf(CombatIds.Staff)].Button);
            yield return Frames(55);
            Still("03_compare_staff");

            Mark("Экипировать посох");
            Click(Field<Button>(screen, "equipButton"));
            yield return Frames(40);
            Assert.AreEqual(CombatIds.Staff, _inv.EquippedWeaponId, "the staff is equipped");
            Log($"VIDEO slots after equipping the staff: {_slots.GetState(0).Id} | {_slots.GetState(1).Id}");

            Mark("Перетаскивание в боевой слот (ПК)");
            if (_slots.GetState(0).Id != CombatIds.Staff)
            {
                Click(cells[screen.CellOf(CombatIds.Staff)].Button);
                yield return Frames(10);
                yield return DragToCombatSlot(screen, screen.CellOf(CombatIds.Staff), 0, null);
                Assert.AreEqual(CombatIds.Staff, _slots.GetState(0).Id, "the staff dragged into slot 1");
            }

            Click(tabs[(int)InventoryCategory.Spells]);
            yield return Frames(15);
            Click(cells[screen.CellOf(CombatIds.Heal)].Button);
            yield return Frames(30);
            yield return DragToCombatSlot(screen, screen.CellOf(CombatIds.Heal), 1, "03_drag_heal_to_slot2");
            Assert.AreEqual(CombatIds.Heal, _slots.GetState(1).Id, "Heal dropped into slot 2");
            yield return Frames(30);
            Still("03_heal_in_slot2");

            Mark("Персонаж: 3D-герой, характеристики, черты расы");
            Click(pages[(int)InventoryPage.Character]);
            yield return Frames(10);
            var preview = screen.GetComponentInChildren<CharacterPreview>(true);
            for (var i = 0; i < 96; i++)
            {
                preview.Rotate(-3.75f); // a full turn, as a mouse drag would
                yield return Frame();
                if (i == 70) Still("03_character_tab");
            }

            yield return Frames(20);

            Mark("Прогресс: уровень, опыт, кривая уровней");
            Click(pages[(int)InventoryPage.Progression]);
            yield return Frames(60);
            Still("03_progress_tab");
            yield return Frames(20);
            _ui.Resume();
            yield return Frames(25);

            Mark("Повышение уровня");
            var level = _prog.Snapshot.Level;
            Assert.IsTrue(_prog.TryGrantXp(_prog.Snapshot.XpToNextLevel, "video.level_up"), "XP granted");
            yield return Frames(20);
            Still("03_level_up_banner");
            yield return Frames(80);
            Assert.AreEqual(level + 1, _prog.Snapshot.Level, "level up");

            Mark("Прогресс и характеристики после уровня");
            _ui.OpenInventory();
            yield return Frames(10);
            Click(pages[(int)InventoryPage.Progression]);
            yield return Frames(55);
            Still("03_progress_after_level_up");
            Click(pages[(int)InventoryPage.Character]);
            yield return Frames(55);
            _ui.Resume();
            yield return Frames(15);

            Mark("Телефон: выбор и назначение касанием");
            yield return EnterPhoneLayout(2400, 1080);
            _ui.OpenInventory();
            yield return Frames(15);
            Click(pages[(int)InventoryPage.Items]);
            yield return Frames(10);
            Click(tabs[(int)InventoryCategory.Spells]);
            yield return Frames(20);
            Click(cells[screen.CellOf(CombatIds.Fireball)].Button);
            yield return Frames(35);
            Still("03_phone_inventory_select");
            Click(Field<ItemSlotView[]>(screen, "combatSlotViews")[1].Button);
            yield return Frames(40);
            Assert.AreEqual(CombatIds.Fireball, _slots.GetState(1).Id, "tap-to-assign on touch");
            Still("03_phone_tap_assigned");
            _ui.Resume();
            yield return Frames(30);
        }

        /// <summary>PC drag and drop from a grid cell onto a combat slot (the ghost icon follows the pointer).</summary>
        private IEnumerator DragToCombatSlot(InventoryScreen screen, int cell, int slot, string still)
        {
            var cells = Field<ItemSlotView[]>(screen, "slots");
            var target = Field<ItemSlotView[]>(screen, "combatSlotViews")[slot];
            var from = ScreenPoint(cells[cell].transform);
            var to = ScreenPoint(target.transform);
            var pointer = new PointerEventData(EventSystem.current) { position = from };
            Assert.IsTrue(screen.BeginDrag(cell, pointer), "can be dragged on PC");
            for (var i = 1; i <= 30; i++)
            {
                pointer.position = Vector2.Lerp(from, to, Mathf.SmoothStep(0f, 1f, i / 30f));
                screen.MoveDrag(pointer);
                yield return Frame();
                if (i == 20 && still != null) Still(still);
            }

            yield return Frames(4);
            screen.Drop(InventoryDropTarget.Kind.CombatSlot, slot);
            screen.EndDrag();
            yield return Frames(20);
        }
    }
}
#endif

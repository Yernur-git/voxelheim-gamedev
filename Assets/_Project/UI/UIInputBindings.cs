using System;
using UnityEngine.InputSystem;

namespace Voxelheim.UI
{
    /// <summary>
    /// Pause and inventory toggles, and "advance" for the dialogue panel. Uses "Player/Pause", "Player/Inventory",
    /// "Player/Interact" and "UI/Submit" from the project-wide actions when they exist (added by Player &amp; Combat);
    /// otherwise creates its own fallback actions (Esc / gamepad Start, I / Tab / gamepad Select, E / Enter / Space /
    /// gamepad South).
    /// </summary>
    public sealed class UIInputBindings : IDisposable
    {
        public const string PauseActionPath = "Player/Pause";
        public const string InventoryActionPath = "Player/Inventory";
        public const string InteractActionPath = "Player/Interact";
        public const string SubmitActionPath = "UI/Submit";

        private readonly InputAction _pause;
        private readonly InputAction _inventory;
        private readonly InputAction _interact;
        private readonly InputAction _submit;
        private readonly InputAction _slot1;
        private readonly InputAction _slot2;
        private readonly InputAction _healthPotion;
        private readonly InputAction _manaPotion;
        private readonly bool _ownsPause;
        private readonly bool _ownsInventory;
        private readonly bool _ownsInteract;

        public UIInputBindings()
        {
            _pause = Find(PauseActionPath);
            if (_pause == null)
            {
                _pause = new InputAction("UI Pause (fallback)", InputActionType.Button);
                _pause.AddBinding("<Keyboard>/escape");
                _pause.AddBinding("<Gamepad>/start");
                _pause.Enable();
                _ownsPause = true;
            }

            _inventory = Find(InventoryActionPath);
            if (_inventory == null)
            {
                _inventory = new InputAction("UI Inventory (fallback)", InputActionType.Button);
                _inventory.AddBinding("<Keyboard>/i");
                _inventory.AddBinding("<Keyboard>/tab");
                _inventory.AddBinding("<Gamepad>/select");
                _inventory.Enable();
                _ownsInventory = true;
            }

            // Read only (no fallbacks): Player & Combat owns the slot keys; the UI shows feedback and drinks potions.
            _slot1 = Find("Player/CombatSlot1");
            _slot2 = Find("Player/CombatSlot2");
            _healthPotion = Find("Player/UseHealthPotion");
            _manaPotion = Find("Player/UseManaPotion");

            _interact = Find(InteractActionPath);
            _submit = Find(SubmitActionPath);
            if (_interact == null && _submit == null)
            {
                _interact = new InputAction("UI Advance (fallback)", InputActionType.Button);
                _interact.AddBinding("<Keyboard>/e");
                _interact.AddBinding("<Keyboard>/enter");
                _interact.AddBinding("<Keyboard>/space");
                _interact.AddBinding("<Gamepad>/buttonSouth");
                _interact.Enable();
                _ownsInteract = true;
            }
        }

        public bool UsesFallbackPause => _ownsPause;
        public bool UsesFallbackInventory => _ownsInventory;
        public bool UsesFallbackAdvance => _ownsInteract;

        public bool PausePressed => _pause != null && _pause.WasPressedThisFrame();
        public bool InventoryPressed => _inventory != null && _inventory.WasPressedThisFrame();

        /// <summary>Interact or Submit was pressed this frame (next dialogue line).</summary>
        public bool AdvancePressed => (_interact != null && _interact.WasPressedThisFrame()) ||
                                      (_submit != null && _submit.WasPressedThisFrame());

        public bool CombatSlot1Pressed => _slot1 != null && _slot1.WasPressedThisFrame();
        public bool CombatSlot2Pressed => _slot2 != null && _slot2.WasPressedThisFrame();
        public bool HealthPotionPressed => _healthPotion != null && _healthPotion.WasPressedThisFrame();
        public bool ManaPotionPressed => _manaPotion != null && _manaPotion.WasPressedThisFrame();

        public void Dispose()
        {
            if (_ownsPause)
            {
                _pause.Disable();
                _pause.Dispose();
            }

            if (_ownsInventory)
            {
                _inventory.Disable();
                _inventory.Dispose();
            }

            if (_ownsInteract)
            {
                _interact.Disable();
                _interact.Dispose();
            }
        }

        private static InputAction Find(string path)
        {
            var asset = InputSystem.actions;
            return asset != null ? asset.FindAction(path, false) : null;
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;
using Voxelheim.Combat;
using Voxelheim.Core;

namespace Voxelheim.Player
{
    /// <summary>
    /// Root of the mobile controls: keeps the two combat slot buttons (attack = slot 1, magic = slot 2) in step with
    /// <see cref="ICombatSlots"/> (icon of the weapon family or spell, cooldown sweep, dimmed when not ready), scales the
    /// left and right control clusters by <see cref="ControlSettings.ButtonScale"/> (subscribes to
    /// <see cref="ControlSettings.Changed"/>) and lets every control go (<see cref="ReleaseAll"/>) when the controls are
    /// hidden under a menu. The slots come from the wired reference or, in the game scene where nothing wires them,
    /// from the player's <see cref="CombatSlots"/> found once.
    /// </summary>
    public sealed class MobileControlsHub : MonoBehaviour
    {
        [Serializable]
        public struct Icons
        {
            public Sprite sword, axe, staff, fireball, heal, spell, empty;
        }

        [SerializeField, Tooltip("The hero's combat slots. Empty = found at runtime.")]
        private InterfaceRef<ICombatSlots> combatSlots;
        [SerializeField] private FloatingJoystick joystick;
        [SerializeField] private MobileActionButton[] slotButtons = Array.Empty<MobileActionButton>();
        [SerializeField, Tooltip("Scaled by ControlSettings.ButtonScale from their own corner (pivot).")]
        private RectTransform[] clusters = Array.Empty<RectTransform>();
        [SerializeField] private Icons icons;
        [SerializeField, Tooltip("Seconds between slot refreshes (icons, cooldowns).")] private float refreshInterval = 0.05f;

        private readonly List<IMobileControl> _controls = new List<IMobileControl>(8);
        private ICombatSlots _slots;
        private bool _searched;
        private float _nextRefresh;
        private float _appliedScale = -1f;

        public ICombatSlots Slots => _slots;
        public float AppliedScale => _appliedScale;
        public IReadOnlyList<RectTransform> Clusters => clusters;
        public FloatingJoystick Joystick => joystick;

        public void Configure(FloatingJoystick stick, MobileActionButton[] buttons, RectTransform[] scaledClusters, Icons iconSet)
        {
            joystick = stick;
            slotButtons = buttons ?? Array.Empty<MobileActionButton>();
            clusters = scaledClusters ?? Array.Empty<RectTransform>();
            icons = iconSet;
        }

        /// <summary>Explicit wiring (tests, runtime spawning); null = search again.</summary>
        public void SetSlots(ICombatSlots slots)
        {
            _slots = slots;
            _searched = slots != null;
            Refresh();
        }

        private void OnEnable()
        {
            ControlSettings.Changed += ApplyScale;
            ApplyScale();
            _controls.Clear();
            GetComponentsInChildren(true, _controls);
        }

        private void OnDisable() => ControlSettings.Changed -= ApplyScale;

        public void ApplyScale()
        {
            var s = ControlSettings.ButtonScale;
            _appliedScale = s;
            foreach (var c in clusters)
                if (c != null) c.localScale = new Vector3(s, s, 1f);
            if (joystick != null) joystick.SetScale(s);
        }

        /// <summary>Lets go of the joystick and every held button (controls hidden or disabled).</summary>
        public void ReleaseAll()
        {
            if (_controls.Count == 0) GetComponentsInChildren(true, _controls);
            foreach (var c in _controls) c?.Release();
        }

        private void Update()
        {
            var now = Time.unscaledTime;
            if (now < _nextRefresh) return;
            _nextRefresh = now + refreshInterval;
            Refresh();
        }

        public void Refresh()
        {
            Resolve();
            foreach (var button in slotButtons)
            {
                if (button == null || button.CombatSlot < 0) continue;
                if (_slots == null || button.CombatSlot >= _slots.Count)
                {
                    button.SetCooldown(0f);
                    button.Ready = true;
                    continue;
                }

                var state = _slots.GetState(button.CombatSlot);
                button.SetIcon(IconFor(state, icons));
                button.SetCooldown(state.CooldownFraction);
                button.Ready = !state.IsEmpty && state.Owned && state.EnoughMana;
            }
        }

        private void Resolve()
        {
            if (_slots != null || _searched) return;
            _slots = combatSlots.Value;
            if (_slots == null) _slots = FindAnyObjectByType<CombatSlots>();
            _searched = _slots != null;
        }

        /// <summary>Icon of a combat slot: the weapon family (variants end with _sword/_axe/_staff) or the spell.</summary>
        public static Sprite IconFor(CombatSlotState state, Icons set)
        {
            if (state.IsEmpty) return set.empty;
            if (state.Kind == CombatSlotKind.Weapon)
            {
                switch (WeaponFamily(state.Id))
                {
                    case 1: return set.axe != null ? set.axe : set.sword;
                    case 2: return set.staff != null ? set.staff : set.sword;
                    default: return set.sword;
                }
            }

            if (state.Id == CombatIds.Fireball && set.fireball != null) return set.fireball;
            if (state.Id == CombatIds.Heal && set.heal != null) return set.heal;
            return state.Icon != null ? state.Icon : set.spell;
        }

        /// <summary>0 sword (and unknown), 1 axe, 2 staff.</summary>
        public static int WeaponFamily(string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return 0;
            if (itemId == CombatIds.Axe || itemId.EndsWith("_axe", StringComparison.Ordinal)) return 1;
            if (itemId == CombatIds.Staff || itemId.EndsWith("_staff", StringComparison.Ordinal)) return 2;
            return 0;
        }
    }
}

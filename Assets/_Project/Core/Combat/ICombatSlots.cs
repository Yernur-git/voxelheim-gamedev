using System;
using System.Collections.Generic;
using UnityEngine;

namespace Voxelheim.Core
{
    public enum CombatSlotKind
    {
        Empty = 0,
        Weapon,
        Spell,
    }

    /// <summary>What a combat slot (or a spell offered for one) shows on the HUD and in the inventory.</summary>
    public struct CombatSlotState
    {
        /// <summary>Item ID (weapon) or spell ID; null or empty for an empty slot.</summary>
        public string Id;
        public CombatSlotKind Kind;

        /// <summary>Spell icon; null for weapons (the UI takes the item icon from the item catalog).</summary>
        public Sprite Icon;

        /// <summary>Localization key of the name (spells); weapons use their item name.</summary>
        public string NameKey;

        public float CooldownRemaining;
        public float CooldownDuration;
        public int ManaCost;

        /// <summary>The player has the mana the action needs (always true for weapons).</summary>
        public bool EnoughMana;

        /// <summary>The weapon is still owned / the spell is known. False: the slot shows as unavailable.</summary>
        public bool Owned;

        public bool IsEmpty => Kind == CombatSlotKind.Empty || string.IsNullOrEmpty(Id);

        /// <summary>Ready to use right now: owned, off cooldown and with enough mana.</summary>
        public bool Ready => !IsEmpty && Owned && EnoughMana && CooldownRemaining <= 0f;

        /// <summary>0 = ready, 1 = the cooldown just started.</summary>
        public float CooldownFraction => CooldownDuration > 0f ? Mathf.Clamp01(CooldownRemaining / CooldownDuration) : 0f;
    }

    /// <summary>
    /// The two active combat slots (Player &amp; Combat). Each slot holds a weapon from the inventory or a known
    /// spell; using a slot performs that action at once (a weapon is equipped first if it is not in the hand).
    /// PC: keys 1 and 2; gamepad: West and right shoulder; touch: the two HUD slot buttons.
    /// The UI assigns slots from the inventory screen and shows icons, cooldowns and mana availability.
    /// </summary>
    public interface ICombatSlots
    {
        int Count { get; }

        CombatSlotState GetState(int slot);

        /// <summary>Spells the player can put into a slot, in display order.</summary>
        IReadOnlyList<string> KnownSpellIds { get; }

        /// <summary>Icon, name, cost and cooldown of a known spell (for the inventory list).</summary>
        bool TryGetSpellInfo(string spellId, out CombatSlotState info);

        /// <summary>True for an owned weapon item or a known spell.</summary>
        bool CanAssign(string id);

        /// <summary>
        /// Puts the weapon or spell into the slot. If it is already in the other slot, the two slots swap.
        /// Null or empty clears the slot.
        /// </summary>
        bool TryAssign(int slot, string id);

        /// <summary>Asks to use the slot on the next player update (on-screen buttons); same rules as the keys.</summary>
        void RequestUse(int slot);

        event Action SlotsChanged;
    }
}

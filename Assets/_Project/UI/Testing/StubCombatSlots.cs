using System;
using System.Collections.Generic;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.UI.Testing
{
    /// <summary>
    /// Test stand-in for Player &amp; Combat's combat slots (UI review screenshots): the sword in slot 1 and a spell in
    /// slot 2 with an adjustable cooldown. Added to the preview scene in memory and removed again; never saved.
    /// </summary>
    public sealed class StubCombatSlots : MonoBehaviour, ICombatSlots
    {
        private static readonly string[] Spells = { "spell.firebolt" };

        public Sprite SpellIcon;
        public float Cooldown;

        public int Count => 2;

        public CombatSlotState GetState(int slot)
        {
            if (slot == 0)
                return new CombatSlotState { Id = "item.sword", Kind = CombatSlotKind.Weapon, EnoughMana = true, Owned = true, CooldownDuration = 0.6f };
            return new CombatSlotState
            {
                Id = Spells[0], Kind = CombatSlotKind.Spell, Icon = SpellIcon, NameKey = "ui.item.category_spell", ManaCost = 12,
                CooldownDuration = 4f, CooldownRemaining = Cooldown, EnoughMana = true, Owned = true,
            };
        }

        public IReadOnlyList<string> KnownSpellIds => Spells;

        public bool TryGetSpellInfo(string spellId, out CombatSlotState info)
        {
            info = GetState(1);
            return spellId == Spells[0];
        }

        public bool CanAssign(string id) => true;

        public bool TryAssign(int slot, string id) => false;

        public void RequestUse(int slot)
        {
        }

        public event Action SlotsChanged
        {
            add { }
            remove { }
        }
    }
}

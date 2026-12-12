using System;
using System.Collections.Generic;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Combat
{
    public enum SlotUseResult
    {
        /// <summary>Empty slot: nothing happened.</summary>
        None = 0,

        /// <summary>A melee swing started (the weapon was equipped first if needed).</summary>
        Attacked,

        /// <summary>A projectile spell started: the caller turns the hero to the aim direction.</summary>
        CastAimed,

        /// <summary>A self spell (heal) started.</summary>
        CastSelf,

        /// <summary>Refused: cooldown, mana, busy, dead or the weapon is no longer owned.</summary>
        Failed,
    }

    /// <summary>
    /// Pure slot assignment rules (no Unity objects), shared by <see cref="CombatSlots"/> and its tests.
    /// </summary>
    public sealed class CombatSlotsModel
    {
        public const int SlotCount = 2;
        private readonly string[] _slots = new string[SlotCount];

        public string this[int slot] => slot >= 0 && slot < SlotCount ? _slots[slot] ?? string.Empty : string.Empty;

        /// <summary>Puts <paramref name="id"/> into the slot; if the other slot holds it, the slots swap.</summary>
        public bool Assign(int slot, string id)
        {
            if (slot < 0 || slot >= SlotCount) return false;
            id ??= string.Empty;
            if (this[slot] == id) return false;
            if (id.Length > 0)
            {
                for (var i = 0; i < SlotCount; i++)
                    if (i != slot && this[i] == id) _slots[i] = this[slot];
            }

            _slots[slot] = id;
            return true;
        }

        public void Set(IReadOnlyList<string> ids)
        {
            for (var i = 0; i < SlotCount; i++) _slots[i] = ids != null && i < ids.Count ? ids[i] ?? string.Empty : string.Empty;
        }

        public List<string> ToList()
        {
            var list = new List<string>(SlotCount);
            for (var i = 0; i < SlotCount; i++) list.Add(this[i]);
            return list;
        }
    }

    /// <summary>
    /// The two active combat slots of the hero (<see cref="ICombatSlots"/>). A slot holds a weapon item or a
    /// known spell; <see cref="TryUse"/> performs it through the same <see cref="MeleeAttacker"/> and
    /// <see cref="SpellCaster"/> as before, so cooldowns, mana, animations and effects are unchanged.
    /// Saved in <see cref="SaveData.combat"/> (v3). Defaults: slot 1 = the equipped weapon, slot 2 = Fireball.
    /// </summary>
    public sealed class CombatSlots : MonoBehaviour, ICombatSlots, ISaveParticipant
    {
        [SerializeField] private InterfaceRef<IInventory> inventory;
        [SerializeField] private MeleeAttacker melee;
        [SerializeField] private SpellCaster caster;
        [SerializeField, Tooltip("Item IDs that can go into a slot (weapons).")]
        private string[] weaponIds = { CombatIds.Sword, CombatIds.Axe, CombatIds.Staff, CombatIds.KnightSword, CombatIds.HunterAxe, CombatIds.RuneStaff };
        [SerializeField, Tooltip("Default of the second slot (the first one takes the equipped weapon).")]
        private string defaultSecondSlot = CombatIds.Fireball;
        [SerializeField, Tooltip("An on-screen press older than this is dropped (pressed while busy).")]
        private float requestLifetime = 0.25f;

        private readonly CombatSlotsModel _model = new CombatSlotsModel();
        private readonly float[] _requestedAt = { float.NegativeInfinity, float.NegativeInfinity };
        private readonly List<string> _knownIds = new List<string>(2);
        private IInventory _inventory;
        private IInventory _subscribed;
        private ICombatant _owner;
        private bool _initialized;

        public event Action SlotsChanged;

        /// <summary>Raised after every use attempt of a non-empty slot (HUD feedback, tests).</summary>
        public event Action<int, SlotUseResult> SlotUsed;

        public int Count => CombatSlotsModel.SlotCount;
        public SaveLoadPhase Phase => SaveLoadPhase.PlayerState;
        public string this[int slot] => _model[slot];

        public void SetSources(IInventory inventorySource, MeleeAttacker meleeAttacker, SpellCaster spellCaster)
        {
            _inventory = inventorySource;
            melee = meleeAttacker;
            caster = spellCaster;
        }

        private void Awake() => Ensure();

        private void OnDestroy()
        {
            if (_subscribed != null) _subscribed.EquipmentChanged -= OnEquipmentChanged;
            _subscribed = null;
        }

        /// <summary>
        /// A weapon equipped in the inventory (e.g. a quest reward) replaces the weapon in the combat slots; otherwise the
        /// next press of that slot would equip the old weapon again. Spells and an already slotted weapon stay as they are.
        /// </summary>
        private void OnEquipmentChanged()
        {
            var equipped = _inventory?.EquippedWeaponId;
            if (!IsWeapon(equipped)) return;
            for (var i = 0; i < Count; i++)
                if (_model[i] == equipped) return;
            for (var i = 0; i < Count; i++)
            {
                if (!IsWeapon(_model[i])) continue;
                if (_model.Assign(i, equipped)) SlotsChanged?.Invoke();
                return;
            }
        }

        private void Ensure()
        {
            _owner ??= GetComponent<ICombatant>();
            _inventory ??= inventory.Value;
            if (melee == null) melee = GetComponent<MeleeAttacker>();
            if (caster == null) caster = GetComponent<SpellCaster>();
            if (_inventory == null && melee != null) _inventory = melee.Inventory; // same inventory as the swings
            if (!ReferenceEquals(_subscribed, _inventory))
            {
                if (_subscribed != null) _subscribed.EquipmentChanged -= OnEquipmentChanged;
                _subscribed = _inventory;
                if (_subscribed != null) _subscribed.EquipmentChanged += OnEquipmentChanged;
            }

            if (_initialized) return;
            _initialized = true;
            ApplyDefaults();
        }

        public IReadOnlyList<string> KnownSpellIds
        {
            get
            {
                Ensure();
                _knownIds.Clear();
                if (caster != null)
                    foreach (var spell in caster.KnownSpells) _knownIds.Add(spell.Id);
                return _knownIds;
            }
        }

        public bool IsWeapon(string id) => !string.IsNullOrEmpty(id) && Array.IndexOf(weaponIds, id) >= 0;

        private bool Owns(string weaponId)
        {
            Ensure();
            return _inventory != null && (_inventory.EquippedWeaponId == weaponId || _inventory.GetCount(weaponId) > 0);
        }

        public bool CanAssign(string id)
        {
            if (string.IsNullOrEmpty(id)) return true;
            if (IsWeapon(id)) return Owns(id);
            return caster != null && caster.FindSpell(id) != null;
        }

        public bool TryAssign(int slot, string id)
        {
            Ensure();
            if (slot < 0 || slot >= Count || !CanAssign(id)) return false;
            if (_model.Assign(slot, id)) SlotsChanged?.Invoke();
            return true;
        }

        public void RequestUse(int slot)
        {
            if (slot < 0 || slot >= Count || Time.timeScale <= 0f) return;
            _requestedAt[slot] = Time.unscaledTime;
        }

        /// <summary>True once per on-screen press that is still fresh (read by the player controller).</summary>
        public bool ConsumeRequest(int slot)
        {
            if (slot < 0 || slot >= Count) return false;
            var fresh = Time.unscaledTime - _requestedAt[slot] <= requestLifetime;
            _requestedAt[slot] = float.NegativeInfinity;
            return fresh;
        }

        /// <summary>Performs the slot: equips its weapon if needed and swings, or casts its spell.</summary>
        public SlotUseResult TryUse(int slot, Vector3 aim)
        {
            Ensure();
            var id = _model[slot];
            if (string.IsNullOrEmpty(id)) return SlotUseResult.None;
            var result = Use(id, aim);
            SlotUsed?.Invoke(slot, result);
            return result;
        }

        private SlotUseResult Use(string id, Vector3 aim)
        {
            if (_owner == null || !_owner.IsAlive) return SlotUseResult.Failed;
            if (IsWeapon(id))
            {
                if (melee == null || _inventory == null || !Owns(id)) return SlotUseResult.Failed;
                if (melee.IsSwinging || melee.CooldownRemaining > 0f) return SlotUseResult.Failed;
                if (_inventory.EquippedWeaponId != id && _inventory.TryEquipWeapon(id) != InventoryResult.Success) return SlotUseResult.Failed;
                return melee.TryAttack() ? SlotUseResult.Attacked : SlotUseResult.Failed;
            }

            var spell = caster != null ? caster.FindSpell(id) : null;
            if (spell == null || caster.TryCast(spell, aim) != CastResult.Success) return SlotUseResult.Failed;
            return spell.Kind == SpellKind.Projectile ? SlotUseResult.CastAimed : SlotUseResult.CastSelf;
        }

        public CombatSlotState GetState(int slot)
        {
            Ensure();
            var id = _model[slot];
            if (string.IsNullOrEmpty(id)) return new CombatSlotState { Id = string.Empty, Kind = CombatSlotKind.Empty };
            if (IsWeapon(id))
            {
                var inHand = _inventory != null && _inventory.EquippedWeaponId == id && melee != null;
                return new CombatSlotState
                {
                    Id = id,
                    Kind = CombatSlotKind.Weapon,
                    Owned = Owns(id),
                    EnoughMana = true,
                    CooldownRemaining = inHand ? melee.CooldownRemaining : 0f,
                    CooldownDuration = inHand ? melee.CooldownDuration : 0f,
                };
            }

            return TryGetSpellInfo(id, out var info) ? info : new CombatSlotState { Id = id, Kind = CombatSlotKind.Spell, Owned = false };
        }

        public bool TryGetSpellInfo(string spellId, out CombatSlotState info)
        {
            Ensure();
            var spell = caster != null ? caster.FindSpell(spellId) : null;
            if (spell == null)
            {
                info = default;
                return false;
            }

            var mana = _owner != null && _owner.CombatVitals != null ? _owner.CombatVitals.Mana : 0f;
            info = new CombatSlotState
            {
                Id = spell.Id,
                Kind = CombatSlotKind.Spell,
                Icon = spell.Icon,
                NameKey = spell.NameKey,
                ManaCost = Mathf.CeilToInt(spell.ManaCost),
                EnoughMana = mana >= spell.ManaCost,
                Owned = true,
                CooldownRemaining = caster.CooldownRemaining(spell),
                CooldownDuration = spell.Cooldown,
            };
            return true;
        }

        private void ApplyDefaults()
        {
            var weapon = _inventory != null && !string.IsNullOrEmpty(_inventory.EquippedWeaponId) ? _inventory.EquippedWeaponId : CombatIds.Sword;
            _model.Set(new[] { weapon, defaultSecondSlot });
        }

        // ------------------------------------------------------------------ ISaveParticipant

        public void ResetForNewGame()
        {
            Ensure();
            ApplyDefaults();
            SlotsChanged?.Invoke();
        }

        public void WriteTo(SaveData data)
        {
            if (data == null) return;
            data.combat ??= new CombatSlotsSaveData();
            data.combat.slots = _model.ToList();
        }

        public void ReadFrom(SaveData data)
        {
            Ensure();
            var saved = data?.combat?.slots;
            if (saved == null || saved.Count == 0)
            {
                ApplyDefaults(); // new game or a save older than v3
            }
            else
            {
                var ids = new string[Count];
                for (var i = 0; i < Count; i++)
                {
                    var id = i < saved.Count ? saved[i] : string.Empty;
                    ids[i] = IsWeapon(id) || (caster != null && caster.FindSpell(id) != null) ? id : string.Empty;
                }

                _model.Set(ids);
            }

            SlotsChanged?.Invoke();
        }
    }
}

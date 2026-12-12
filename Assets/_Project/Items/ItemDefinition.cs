using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Items
{
    /// <summary>
    /// Design data of one item (ID category "item"). Never mutated at runtime: the inventory works
    /// with the <see cref="ItemSpec"/> built by <see cref="ToSpec"/>.
    /// </summary>
    [CreateAssetMenu(menuName = "Voxelheim/Items/Item Definition", fileName = "Item_")]
    public sealed class ItemDefinition : GameDefinition
    {
        [SerializeField] private ItemCategory category = ItemCategory.Resource;

        [SerializeField, Min(1), Tooltip("Weapons always stack to 1.")]
        private int maxStack = 20;

        [SerializeField, Min(0), Tooltip("Vendor price for one item. 0 = the vendor does not sell it.")]
        private int buyPrice;

        [SerializeField, Min(0), Tooltip("Gold paid by the vendor for one item. 0 = cannot be sold.")]
        private int sellPrice;

        [Header("Text (localization keys; empty = <id>.name / <id>.desc)")]
        [SerializeField] private string nameKey;
        [SerializeField] private string descriptionKey;
        [SerializeField, Tooltip("English fallback when the key is missing.")]
        private string defaultName;

        [Header("Presentation")]
        [SerializeField] private Sprite icon;

        [Header("Weapon (category Weapon)")]
        [SerializeField, Min(0f)] private float baseDamage;
        [SerializeField] private DamageType damageType = DamageType.Physical;
        [SerializeField, Min(0f), Tooltip("Metres.")] private float range = 2f;
        [SerializeField, Min(0f), Tooltip("Seconds between attacks.")] private float cooldown = 0.8f;

        [Header("Consumable (category Consumable)")]
        [SerializeField, Min(0f)] private float restoreHealth;
        [SerializeField, Min(0f)] private float restoreMana;

        public override string IdCategory => StableId.Item;

        public ItemCategory Category => category;
        public int MaxStack => category == ItemCategory.Weapon ? 1 : Mathf.Max(1, maxStack);
        public int BuyPrice => buyPrice;
        public int SellPrice => sellPrice;
        public string NameKey => string.IsNullOrEmpty(nameKey) ? Id + ".name" : nameKey;
        public string DescriptionKey => string.IsNullOrEmpty(descriptionKey) ? Id + ".desc" : descriptionKey;
        public string DefaultName => string.IsNullOrEmpty(defaultName) ? Id : defaultName;
        public Sprite Icon => icon;

        public WeaponInfo Weapon => category == ItemCategory.Weapon
            ? new WeaponInfo(Id, baseDamage, damageType, range, cooldown)
            : default;

        public ConsumableEffect Consumable => category == ItemCategory.Consumable
            ? new ConsumableEffect(restoreHealth, restoreMana)
            : default;

        /// <summary>Immutable runtime copy. Throws when the ID is invalid.</summary>
        public ItemSpec ToSpec()
        {
            return new ItemSpec(Id, category, MaxStack, buyPrice, sellPrice, Weapon, Consumable,
                NameKey, DescriptionKey, DefaultName);
        }

#if UNITY_EDITOR
        protected override void OnValidate()
        {
            base.OnValidate();
            if (category == ItemCategory.Weapon && maxStack != 1) maxStack = 1;
            if (sellPrice > 0 && buyPrice > 0 && sellPrice > buyPrice)
            {
                Debug.LogWarning($"Item '{Id}': sell price {sellPrice} is higher than buy price {buyPrice} (infinite gold loop).", this);
            }
        }
#endif
    }
}

using UnityEngine;
using UnityEngine.UI;

namespace Voxelheim.UI
{
    /// <summary>One inventory slot: icon, quantity, rarity ring and selection frame. Texts change only with the values.</summary>
    public sealed class ItemSlotView : MonoBehaviour
    {
        [SerializeField] private Button button;
        [SerializeField] private Image icon;
        [SerializeField] private Text quantityText;
        [SerializeField] private GameObject selection;
        [SerializeField, Tooltip("Optional ring in the rarity colour (hidden for empty cells).")]
        private Image rarityFrame;

        private int _shownQuantity = -1;

        public Button Button => button;
        public Sprite Icon => icon != null && icon.enabled ? icon.sprite : null;

        public void Show(Sprite sprite, int quantity, bool selected)
        {
            if (icon != null)
            {
                icon.sprite = sprite;
                icon.enabled = sprite != null;
            }

            if (quantityText != null && quantity != _shownQuantity)
            {
                _shownQuantity = quantity;
                quantityText.text = quantity > 1 ? UINumbers.Get(quantity) : string.Empty;
            }

            if (selection != null) selection.SetActive(selected);
            if (rarityFrame != null && sprite == null) rarityFrame.enabled = false;
        }

        /// <summary>Rarity ring colour (call after <see cref="Show"/>).</summary>
        public void SetRarity(ItemRarity rarity)
        {
            if (rarityFrame == null) return;
            rarityFrame.enabled = icon != null && icon.enabled;
            rarityFrame.color = UIPalette.Rarity(rarity);
        }

        public void Clear() => Show(null, 0, false);
    }
}

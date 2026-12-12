using UnityEngine;
using UnityEngine.UI;

namespace Voxelheim.UI
{
    /// <summary>A row of the vendor screen: icon, name, price and a buy/sell button.</summary>
    public sealed class VendorRowView : MonoBehaviour
    {
        [SerializeField] private Image icon;
        [SerializeField] private Text nameText;
        [SerializeField] private Text priceText;
        [SerializeField] private Button button;
        [SerializeField] private Text buttonText;
        [SerializeField, Tooltip("Optional rarity ring around the icon.")]
        private Image rarityFrame;

        private int _shownPrice = int.MinValue;

        public Button Button => button;

        public void Show(Sprite sprite, string itemName, int price, string buttonLabel)
        {
            if (icon != null)
            {
                icon.sprite = sprite;
                icon.enabled = sprite != null;
            }

            if (nameText != null) nameText.text = itemName;
            if (priceText != null && price != _shownPrice)
            {
                _shownPrice = price;
                priceText.text = UINumbers.Get(price);
            }
            if (buttonText != null) buttonText.text = buttonLabel;
        }

        /// <summary>Rarity colour of the item and whether the price can be paid (unaffordable prices turn red).</summary>
        public void Decorate(ItemRarity rarity, bool affordable)
        {
            if (rarityFrame != null) rarityFrame.color = UIPalette.Rarity(rarity);
            if (priceText != null) priceText.color = affordable ? UIPalette.Accent : UIPalette.Danger;
        }
    }
}

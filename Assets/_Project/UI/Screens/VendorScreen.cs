using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Voxelheim.Core;
using Voxelheim.Items;

namespace Voxelheim.UI
{
    /// <summary>
    /// Blacksmith: buy weapons/potions, sell resources and spare items. Every trade goes through
    /// <see cref="IInventory.TryBuy"/> / <see cref="IInventory.TrySell"/>; failures show a message and change nothing.
    /// </summary>
    public sealed class VendorScreen : UIScreen
    {
        [SerializeField] private List<ItemDefinition> stock = new List<ItemDefinition>();
        [SerializeField] private RectTransform buyContainer;
        [SerializeField] private RectTransform sellContainer;
        [SerializeField] private VendorRowView rowTemplate;
        [SerializeField] private Text goldText;
        [SerializeField, Tooltip("Optional. When empty, trade results use the shared message banner.")]
        private Text messageText;
        [SerializeField] private Text emptySellText;
        [SerializeField] private Button closeButton;
        [SerializeField, Tooltip("Optional rewarded offers (bonus gold, a health potion); hidden when no ad is ready.")]
        private RewardedOfferButton[] offers = new RewardedOfferButton[0];

        private readonly List<VendorRowView> _buyRows = new List<VendorRowView>();
        private readonly List<VendorRowView> _sellRows = new List<VendorRowView>();
        private readonly List<string> _buyIds = new List<string>();
        private readonly List<string> _sellIds = new List<string>();
        private readonly Dictionary<string, int> _sellCounts = new Dictionary<string, int>();

        protected override void OnBind()
        {
            if (rowTemplate != null) rowTemplate.gameObject.SetActive(false);
            Listen(closeButton, Ui.CloseOverlay);
            foreach (var offer in offers)
                if (offer != null) offer.Bind(Ui);
        }

        protected override void OnShown()
        {
            SetMessage(string.Empty, false);
        }

        public void Buy(string itemId)
        {
            var inventory = Ui.Inventory;
            if (inventory == null) return;
            var result = inventory.TryBuy(itemId, 1);
            ShowResult(result, "ui.vendor.bought", "Bought: {0}", itemId);
        }

        public void Sell(string itemId)
        {
            var inventory = Ui.Inventory;
            if (inventory == null) return;
            var result = inventory.TrySell(itemId, 1);
            ShowResult(result, "ui.vendor.sold", "Sold: {0}", itemId);
        }

        private void ShowResult(InventoryResult result, string successKey, string successFallback, string itemId)
        {
            if (result == InventoryResult.Success) SetMessage(F(successKey, successFallback, Ui.ItemName(itemId)), false);
            else SetMessage(Ui.ResultMessage(result), true);
            Refresh();
        }

        private void SetMessage(string message, bool isError)
        {
            if (messageText == null)
            {
                if (!string.IsNullOrEmpty(message)) Ui.ShowMessage(message, isError);
                return;
            }

            messageText.text = message;
            messageText.color = isError ? UIPalette.Danger : UIPalette.Accent;
        }

        public override void Refresh()
        {
            var inventory = Ui.Inventory;
            if (goldText != null) goldText.text = UINumbers.Get(inventory != null ? inventory.Gold : 0);
            foreach (var offer in offers)
                if (offer != null) offer.Refresh();

            _buyIds.Clear();
            foreach (var item in stock)
            {
                if (item != null && item.BuyPrice > 0) _buyIds.Add(item.Id);
            }

            for (var i = 0; i < _buyIds.Count; i++)
            {
                var row = GetRow(_buyRows, buyContainer, i, true);
                if (row == null) break;
                row.gameObject.SetActive(true);
                Ui.TryGetItem(_buyIds[i], out var definition);
                var price = definition != null ? definition.BuyPrice : 0;
                row.Show(Ui.ItemIcon(_buyIds[i]), Ui.ItemName(_buyIds[i]), price, L("ui.vendor.buy", "Buy"));
                row.Decorate(ItemRarities.Of(definition), inventory != null && inventory.Gold >= price);
                SetInteractable(row.Button, inventory != null);
            }

            Hide(_buyRows, _buyIds.Count);

            _sellIds.Clear();
            _sellCounts.Clear();
            if (inventory != null)
            {
                foreach (var stack in inventory.Items)
                {
                    if (!Ui.TryGetItem(stack.ItemId, out var definition) || definition.SellPrice <= 0) continue;
                    if (_sellCounts.TryGetValue(stack.ItemId, out var count)) _sellCounts[stack.ItemId] = count + stack.Quantity;
                    else
                    {
                        _sellCounts.Add(stack.ItemId, stack.Quantity);
                        _sellIds.Add(stack.ItemId);
                    }
                }
            }

            for (var i = 0; i < _sellIds.Count; i++)
            {
                var row = GetRow(_sellRows, sellContainer, i, false);
                if (row == null) break;
                row.gameObject.SetActive(true);
                var id = _sellIds[i];
                Ui.TryGetItem(id, out var definition);
                row.Show(Ui.ItemIcon(id), $"{Ui.ItemName(id)}  ×{_sellCounts[id]}", definition.SellPrice, L("ui.vendor.sell", "Sell"));
                row.Decorate(ItemRarities.Of(definition), true);
            }

            Hide(_sellRows, _sellIds.Count);
            if (emptySellText != null)
            {
                emptySellText.gameObject.SetActive(_sellIds.Count == 0);
                emptySellText.text = L("ui.vendor.nothing_to_sell", "Nothing to sell.");
            }
        }

        private VendorRowView GetRow(List<VendorRowView> rows, RectTransform container, int index, bool buy)
        {
            while (rows.Count <= index)
            {
                if (rowTemplate == null || container == null) return null;
                var row = Instantiate(rowTemplate, container);
                var rowIndex = rows.Count;
                row.name = (buy ? "BuyRow" : "SellRow") + rowIndex;
                if (buy) row.Button.onClick.AddListener(() => Buy(_buyIds[rowIndex]));
                else row.Button.onClick.AddListener(() => Sell(_sellIds[rowIndex]));
                rows.Add(row);
            }

            return rows[index];
        }

        private static void Hide(List<VendorRowView> rows, int fromIndex)
        {
            for (var i = fromIndex; i < rows.Count; i++) rows[i].gameObject.SetActive(false);
        }
    }
}

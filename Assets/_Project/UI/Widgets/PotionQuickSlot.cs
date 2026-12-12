using UnityEngine;
using UnityEngine.UI;

namespace Voxelheim.UI
{
    /// <summary>
    /// HUD quick slot of one potion type: its icon, how many are in the bag and the key hint (PC). A tap / click asks the
    /// player to drink one through <see cref="GameUIController.RequestUseConsumable"/> (the UseHealthPotion / UseManaPotion
    /// keys are handled by Player &amp; Combat; the slot only flashes). Greyed out when none are left. Texts change only with
    /// the count.
    /// </summary>
    public sealed class PotionQuickSlot : MonoBehaviour
    {
        [SerializeField] private string itemId = "item.potion_health";
        [SerializeField] private Button button;
        [SerializeField] private Image icon;
        [SerializeField] private Text countText;
        [SerializeField] private Text keyText;
        [SerializeField] private CanvasGroup group;
        [SerializeField] private Image pressFlash;

        private GameUIController _ui;
        private int _shownCount = -1;
        private bool _shownTouch;
        private bool _touchKnown;
        private float _flash;

        public string ItemId => itemId;
        public int ShownCount => _shownCount;

        public void Bind(GameUIController ui)
        {
            _ui = ui;
            if (button != null) button.onClick.AddListener(Use);
            if (icon != null && icon.sprite == null) icon.sprite = ui.ItemIcon(itemId);
            _shownCount = -1;
        }

        public void Use()
        {
            if (_ui == null) return;
            _flash = 1f;
            _ui.RequestUseConsumable(itemId);
        }

        /// <summary>Press feedback only (the key was handled by Player &amp; Combat).</summary>
        public void Flash() => _flash = 1f;

        public void Refresh()
        {
            if (_ui == null) return;
            var count = _ui.Inventory != null ? _ui.Inventory.GetCount(itemId) : 0;
            if (count != _shownCount)
            {
                _shownCount = count;
                if (countText != null) countText.text = UINumbers.Get(count);
                if (icon != null) icon.color = count > 0 ? Color.white : new Color(0.55f, 0.55f, 0.55f, 0.6f);
                if (group != null) group.alpha = count > 0 ? 1f : 0.7f;
            }

            var touch = UILayoutMode.IsTouch;
            if (_touchKnown && touch == _shownTouch) return;
            _touchKnown = true;
            _shownTouch = touch;
            if (keyText != null) keyText.enabled = !touch;
        }

        private void Update()
        {
            if (pressFlash == null || (_flash <= 0f && !pressFlash.enabled)) return;
            _flash = Mathf.Max(0f, _flash - Time.unscaledDeltaTime * 6f);
            var c = pressFlash.color;
            c.a = _flash * 0.4f;
            pressFlash.color = c;
            pressFlash.enabled = _flash > 0f;
        }
    }
}

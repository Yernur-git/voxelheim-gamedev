using UnityEngine;
using UnityEngine.UI;
using Voxelheim.Core;

namespace Voxelheim.UI
{
    /// <summary>
    /// A voluntary rewarded-ad offer button (revive on the death screen, bonus gold / a health potion at the vendor):
    /// visible only while <see cref="IRewardedOffers.CanOffer"/> is true, labelled with the offer's own text key
    /// (<see cref="IRewardedOffers.RewardTextKey"/>, falling back to the UI's text). Never required: every screen it is
    /// on works without it.
    /// </summary>
    public sealed class RewardedOfferButton : MonoBehaviour
    {
        [SerializeField] private RewardedPlacement placement;
        [SerializeField] private Button button;
        [SerializeField] private Text label;
        [SerializeField, Tooltip("UI text when the offer service gives no key.")]
        private string fallbackKey = "ui.offer.revive";
        [SerializeField] private string fallbackText = "Watch an ad: revive here";

        private GameUIController _ui;
        private IRewardedOffers _offers;

        public RewardedPlacement Placement => placement;
        public bool IsShown => gameObject.activeSelf;

        public void Bind(GameUIController ui)
        {
            _ui = ui;
            if (button != null) button.onClick.AddListener(Claim);
        }

        private void Claim()
        {
            if (_ui == null) return;
            if (placement == RewardedPlacement.Revive) _ui.ClaimRevive();
            else _ui.ClaimVendorOffer(placement);
        }

        /// <summary>Shows or hides the button for the current offer state and refreshes its label.</summary>
        public void Refresh()
        {
            var offers = _ui != null ? _ui.RewardedOffers : null;
            Track(offers);
            var show = offers != null && offers.CanOffer(placement);
            if (gameObject.activeSelf != show) gameObject.SetActive(show);
            if (!show || label == null) return;
            var key = offers.RewardTextKey(placement);
            var fallback = _ui.Loc(fallbackKey, fallbackText);
            label.text = string.IsNullOrEmpty(key) ? fallback : _ui.Loc(key, fallback);
        }

        private void Track(IRewardedOffers offers)
        {
            if (ReferenceEquals(offers, _offers)) return;
            if (_offers != null) _offers.Changed -= OnOffersChanged;
            _offers = offers;
            if (_offers != null) _offers.Changed += OnOffersChanged;
        }

        private void OnOffersChanged()
        {
            if (this != null) Refresh();
        }

        private void OnDestroy() => Track(null);
    }
}

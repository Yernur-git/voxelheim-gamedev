using UnityEngine;
using UnityEngine.UI;

namespace Voxelheim.UI
{
    /// <summary>
    /// Death/retry screen: what the death penalty removed (<see cref="GameUIController.DeathLossText"/>), Retry (the
    /// normal way on) and, only when an ad is ready, a voluntary rewarded "Revive" (<see cref="RewardedOfferButton"/>,
    /// revive on the spot and keep the resources). The penalty, the save and the respawn are done by
    /// <see cref="DeathCoordinatorBehaviour"/>; this screen only shows the result and sends Retry / Revive.
    /// </summary>
    public sealed class DeathScreen : UIScreen
    {
        [SerializeField] private Text lossText;
        [SerializeField] private Button retryButton;
        [SerializeField, Tooltip("Optional rewarded revive offer (hidden when no ad is ready).")]
        private RewardedOfferButton reviveOffer;

        public Button RetryButton => retryButton;
        public RewardedOfferButton ReviveOffer => reviveOffer;
        public string LossText => lossText != null ? lossText.text : string.Empty;

        protected override void OnBind()
        {
            Listen(retryButton, Ui.RequestRetry);
            if (reviveOffer != null) reviveOffer.Bind(Ui);
        }

        public override void Refresh()
        {
            if (lossText != null) lossText.text = Ui.DeathLossText();
            if (reviveOffer != null) reviveOffer.Refresh();
        }
    }
}

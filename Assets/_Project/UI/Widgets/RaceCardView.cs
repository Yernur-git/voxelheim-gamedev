using UnityEngine;
using UnityEngine.UI;

namespace Voxelheim.UI
{
    /// <summary>
    /// A selectable card: races on the race selection screen (portrait, name, short description and the race traits),
    /// factions on the faction choice (name and description only).
    /// </summary>
    public sealed class RaceCardView : MonoBehaviour
    {
        [SerializeField] private Button button;
        [SerializeField] private Text nameText;
        [SerializeField] private Text descriptionText;
        [SerializeField, Tooltip("Race traits (damage bonuses) or other short lines.")]
        private Text statsText;
        [SerializeField] private GameObject selection;
        [SerializeField, Tooltip("Optional portrait.")]
        private Image icon;

        public Button Button => button;

        public void Show(string raceName, string description, string stats, bool selected)
        {
            if (nameText != null) nameText.text = raceName;
            if (descriptionText != null) descriptionText.text = description;
            if (statsText != null) statsText.text = stats;
            if (selection != null) selection.SetActive(selected);
        }

        public void SetIcon(Sprite sprite)
        {
            if (icon == null) return;
            icon.sprite = sprite;
            icon.enabled = sprite != null;
        }
    }
}

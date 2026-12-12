using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Voxelheim.Core;

namespace Voxelheim.UI
{
    /// <summary>
    /// The one-time faction choice (<see cref="IFactionChoice"/>): one card per faction (name and description from
    /// <see cref="FactionInfo.NameKey"/>/<see cref="FactionInfo.DescriptionKey"/>); Join sends the selection back.
    /// Same widgets and look as the race selection.
    /// </summary>
    public sealed class FactionChoiceScreen : UIScreen
    {
        [SerializeField] private RectTransform cardContainer;
        [SerializeField] private RaceCardView cardTemplate;
        [SerializeField] private Button confirmButton;
        [SerializeField] private Button laterButton;

        private readonly List<RaceCardView> _cards = new List<RaceCardView>();
        private string _selectedFactionId;

        public string SelectedFactionId => _selectedFactionId;

        protected override void OnBind()
        {
            if (cardTemplate != null) cardTemplate.gameObject.SetActive(false);
            Listen(confirmButton, () => Ui.ChooseFaction(_selectedFactionId));
            Listen(laterButton, Ui.CloseFactionChoice);
        }

        protected override void OnShown()
        {
            _selectedFactionId = null;
        }

        public void Select(string factionId)
        {
            _selectedFactionId = factionId;
            Refresh();
        }

        public override void Refresh()
        {
            var factions = Ui.FactionChoice != null ? Ui.FactionChoice.Factions : null;
            var count = factions?.Count ?? 0;
            if (!Contains(factions, _selectedFactionId)) _selectedFactionId = null;

            for (var i = 0; i < count; i++)
            {
                var card = GetCard(i);
                if (card == null) break;
                var faction = factions[i];
                card.gameObject.SetActive(true);
                card.Show(L(faction.NameKey, faction.FactionId), L(faction.DescriptionKey, string.Empty), string.Empty,
                    faction.FactionId == _selectedFactionId);
            }

            for (var i = count; i < _cards.Count; i++) _cards[i].gameObject.SetActive(false);
            SetInteractable(confirmButton, _selectedFactionId != null);
        }

        private static bool Contains(IReadOnlyList<FactionInfo> factions, string factionId)
        {
            if (factions == null || factionId == null) return false;
            for (var i = 0; i < factions.Count; i++)
            {
                if (factions[i].FactionId == factionId) return true;
            }

            return false;
        }

        private RaceCardView GetCard(int index)
        {
            while (_cards.Count <= index)
            {
                if (cardTemplate == null || cardContainer == null) return null;
                var card = Instantiate(cardTemplate, cardContainer);
                card.name = "FactionCard" + _cards.Count;
                var cardIndex = _cards.Count;
                card.Button.onClick.AddListener(() => OnCardClicked(cardIndex));
                _cards.Add(card);
            }

            return _cards[index];
        }

        private void OnCardClicked(int index)
        {
            var factions = Ui.FactionChoice != null ? Ui.FactionChoice.Factions : null;
            if (factions != null && index < factions.Count) Select(factions[index].FactionId);
        }
    }
}

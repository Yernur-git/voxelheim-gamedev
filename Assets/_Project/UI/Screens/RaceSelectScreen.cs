using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using Voxelheim.Core;

namespace Voxelheim.UI
{
    /// <summary>
    /// Race selection over the menu camp: compact cards along the bottom (portrait, name, short description, race traits)
    /// and a stats panel for the selected race — health, mana, physical and magic power, defense, speed (from
    /// <see cref="IProgression.Races"/>; the bars compare the races with each other, nothing is hard-coded) and the race
    /// traits. Selecting a card (or tapping a hero in the 3D camp, <see cref="IMenuStage.RaceClicked"/>) focuses that hero
    /// (<see cref="IMenuStage.FocusRace"/>). Back returns to the title; Start adventure plays the camp's start transition and
    /// then starts the game (<see cref="GameUIController.StartAdventure"/>). Names and descriptions come from
    /// Progression's table (<see cref="RaceInfo.NameKey"/>, <see cref="LocalizationKeys.DescriptionOf"/>).
    /// </summary>
    public sealed class RaceSelectScreen : UIScreen
    {
        public const int StatRows = 6;

        [SerializeField] private RectTransform cardContainer;
        [SerializeField] private RaceCardView cardTemplate;
        [SerializeField] private Button confirmButton;
        [SerializeField] private Button backButton;

        [Header("Portraits")]
        [SerializeField] private string[] portraitRaceIds = new string[0];
        [SerializeField] private Sprite[] portraits = new Sprite[0];

        [Header("Stats panel")]
        [SerializeField] private Text panelName;
        [SerializeField] private Text panelDescription;
        [SerializeField, Tooltip("Health, mana, physical, magic, defense, speed.")]
        private Text[] statValues = new Text[0];
        [SerializeField] private Image[] statFills = new Image[0];
        [SerializeField] private Text traitsText;
        [SerializeField] private Image panelPortrait;

        private readonly List<RaceCardView> _cards = new List<RaceCardView>();
        private readonly StringBuilder _builder = new StringBuilder();
        private string _selectedRaceId;
        private IMenuStage _stage;

        public string SelectedRaceId => _selectedRaceId;

        protected override void OnBind()
        {
            if (cardTemplate != null) cardTemplate.gameObject.SetActive(false);
            Listen(confirmButton, () => Ui.StartAdventure(_selectedRaceId));
            Listen(backButton, Ui.ShowMainMenu);
        }

        private void OnEnable()
        {
            MenuStage.CurrentChanged += OnStageChanged;
            OnStageChanged();
        }

        private void OnDisable()
        {
            MenuStage.CurrentChanged -= OnStageChanged;
            AttachStage(null);
        }

        private void OnStageChanged()
        {
            AttachStage(MenuStage.Current);
            if (_stage != null && _selectedRaceId != null) _stage.FocusRace(_selectedRaceId);
        }

        private void AttachStage(IMenuStage stage)
        {
            if (_stage == stage) return;
            if (_stage != null) _stage.RaceClicked -= OnHeroClicked;
            _stage = stage;
            if (_stage != null) _stage.RaceClicked += OnHeroClicked;
        }

        private void OnHeroClicked(string raceId)
        {
            if (Ui == null || Ui.IsStartingAdventure) return;
            var races = Ui.Progression != null ? Ui.Progression.Races : null;
            if (races != null && ContainsRace(races, raceId)) Select(raceId);
        }

        public void Select(string raceId)
        {
            var changed = raceId != _selectedRaceId;
            _selectedRaceId = raceId;
            Refresh();
            if (changed && MenuStage.Current != null) MenuStage.Current.FocusRace(_selectedRaceId);
        }

        protected override void OnShown()
        {
            Refresh();
            if (MenuStage.Current != null) MenuStage.Current.FocusRace(_selectedRaceId);
        }

        public override void Refresh()
        {
            var races = Ui.Progression != null ? Ui.Progression.Races : null;
            var count = races?.Count ?? 0;

            if (count > 0 && !ContainsRace(races, _selectedRaceId)) _selectedRaceId = races[0].RaceId;
            if (count == 0) _selectedRaceId = null;

            for (var i = 0; i < count; i++)
            {
                var card = GetCard(i);
                if (card == null) break;
                var race = races[i];
                card.gameObject.SetActive(true);
                card.SetIcon(Portrait(race.RaceId));
                card.Show(L(race.NameKey, race.RaceId), L(LocalizationKeys.DescriptionOf(race.RaceId), string.Empty), Traits(race.BaseStats),
                    race.RaceId == _selectedRaceId);
            }

            for (var i = count; i < _cards.Count; i++) _cards[i].gameObject.SetActive(false);
            RefreshPanel(races);
            var starting = Ui.IsStartingAdventure;
            SetInteractable(confirmButton, _selectedRaceId != null && !starting);
            SetInteractable(backButton, !starting);
            if (count == 0) Ui.ShowMessage(L("ui.race.unavailable", "Races are not available."), true);
        }

        private void RefreshPanel(IReadOnlyList<RaceInfo> races)
        {
            var index = -1;
            for (var i = 0; races != null && i < races.Count; i++)
                if (races[i].RaceId == _selectedRaceId) index = i;
            if (index < 0)
            {
                if (panelName != null) panelName.text = string.Empty;
                if (panelDescription != null) panelDescription.text = string.Empty;
                if (traitsText != null) traitsText.text = string.Empty;
                return;
            }

            var race = races[index];
            if (panelName != null) panelName.text = L(race.NameKey, race.RaceId);
            if (panelDescription != null) panelDescription.text = L(LocalizationKeys.DescriptionOf(race.RaceId), string.Empty);
            if (panelPortrait != null)
            {
                panelPortrait.sprite = Portrait(race.RaceId);
                panelPortrait.enabled = panelPortrait.sprite != null;
            }

            var s = race.BaseStats;
            for (var row = 0; row < StatRows; row++)
            {
                var value = StatValue(s, row);
                var max = 0f;
                for (var i = 0; i < races.Count; i++) max = Mathf.Max(max, StatValue(races[i].BaseStats, row));
                if (row < statValues.Length && statValues[row] != null) statValues[row].text = StatText(s, row);
                // Compared with the best race: 40% of the bar is the floor, so small differences stay visible.
                if (row < statFills.Length && statFills[row] != null) statFills[row].fillAmount = max > 0f ? 0.4f + 0.6f * Mathf.Clamp01(value / max) : 0f;
            }

            if (traitsText != null) traitsText.text = Traits(s);
        }

        private static float StatValue(in CharacterStats s, int row)
        {
            switch (row)
            {
                case 0: return s.MaxHealth;
                case 1: return s.MaxMana;
                case 2: return s.PhysicalPower;
                case 3: return s.MagicPower;
                case 4: return s.Defense;
                default: return s.MoveSpeedMultiplier;
            }
        }

        private static string StatText(in CharacterStats s, int row)
        {
            switch (row)
            {
                case 0: return UINumbers.Get(Mathf.RoundToInt(s.MaxHealth));
                case 1: return UINumbers.Get(Mathf.RoundToInt(s.MaxMana));
                case 2: return UINumbers.Get(Mathf.RoundToInt(s.PhysicalPower));
                case 3: return UINumbers.Get(Mathf.RoundToInt(s.MagicPower));
                case 4: return UINumbers.Get(Mathf.RoundToInt(s.Defense));
                default: return Mathf.RoundToInt(s.MoveSpeedMultiplier * 100f) + "%";
            }
        }

        private Sprite Portrait(string raceId)
        {
            for (var i = 0; i < portraitRaceIds.Length && i < portraits.Length; i++)
                if (portraitRaceIds[i] == raceId) return portraits[i];
            return null;
        }

        private static bool ContainsRace(IReadOnlyList<RaceInfo> races, string raceId)
        {
            if (raceId == null) return false;
            for (var i = 0; i < races.Count; i++)
            {
                if (races[i].RaceId == raceId) return true;
            }

            return false;
        }

        private RaceCardView GetCard(int index)
        {
            while (_cards.Count <= index)
            {
                if (cardTemplate == null || cardContainer == null) return null;
                var card = Instantiate(cardTemplate, cardContainer);
                card.name = "RaceCard" + _cards.Count;
                var cardIndex = _cards.Count;
                card.Button.onClick.AddListener(() => OnCardClicked(cardIndex));
                _cards.Add(card);
            }

            return _cards[index];
        }

        private void OnCardClicked(int index)
        {
            if (Ui.IsStartingAdventure) return;
            var races = Ui.Progression != null ? Ui.Progression.Races : null;
            if (races != null && index < races.Count) Select(races[index].RaceId);
        }

        /// <summary>
        /// The race traits: "Magic damage: +20%" (green) / "Physical damage: −20%" (red) lines from the race damage bonuses,
        /// or the "universal" trait when the race has none.
        /// </summary>
        private string Traits(CharacterStats stats)
        {
            _builder.Clear();
            BonusLine("ui.race.bonus_physical", "Physical damage: {0}", stats.PhysicalDamageBonus);
            BonusLine("ui.race.bonus_magic", "Magic damage: {0}", stats.MagicDamageBonus);
            if (_builder.Length == 0) _builder.Append(L("ui.race.trait_universal", "Universal: equally good with weapons and magic"));
            return _builder.ToString().TrimEnd('\n');
        }

        /// <summary>"Magic damage: +20%" (green) / "Physical damage: −20%" (red); nothing when the bonus rounds to 0 %.</summary>
        private void BonusLine(string key, string fallback, float bonus)
        {
            var text = BonusText(bonus);
            if (text == null) return;
            var colour = bonus > 0f ? "#6BE38C" : "#E2483D";
            _builder.Append(F(key, fallback, $"<color={colour}>{text}</color>")).Append('\n');
        }

        /// <summary>"+20%" / "−20%" (true minus sign) for a fraction, or null when it rounds to 0 % or is not a number.</summary>
        public static string BonusText(float bonus)
        {
            if (float.IsNaN(bonus) || float.IsInfinity(bonus)) return null;
            var percent = Mathf.RoundToInt(bonus * 100f);
            if (percent == 0) return null;
            return percent > 0 ? "+" + percent + "%" : "−" + (-percent) + "%";
        }
    }
}

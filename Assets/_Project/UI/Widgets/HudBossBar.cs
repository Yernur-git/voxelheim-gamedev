using UnityEngine;
using UnityEngine.UI;
using Voxelheim.Core;

namespace Voxelheim.UI
{
    /// <summary>
    /// Wide boss health bar at the top centre of the HUD: name, health and "Phase N" of the engaged boss
    /// (<see cref="BossTargets.Find"/> around the player). Hidden when there is none and under every menu. Texts change only
    /// when the boss, its phase, its rounded health or the language change; the fill only when the value changes.
    /// While it is shown, <see cref="HudTargetFrame"/> never draws a boss (no two bars). Display only.
    /// </summary>
    public sealed class HudBossBar : MonoBehaviour
    {
        [SerializeField] private GameObject bar;
        [SerializeField] private Text nameText;
        [SerializeField] private Text phaseText;
        [SerializeField] private Text valueText;
        [SerializeField] private Image healthFill;
        [SerializeField, Min(1f)] private float range = 30f;

        private GameUIController _ui;
        private IBossTarget _shown;
        private int _shownPhase = -1;
        private int _shownHealth = -1;
        private int _shownMax = -1;
        private float _shownFill = -1f;
        private string _shownLanguage;

        /// <summary>The boss whose bar is shown, or null.</summary>
        public IBossTarget Boss => _shown;

        public bool IsShown => bar != null && bar.activeSelf;
        public string NameLabel => nameText != null ? nameText.text : string.Empty;
        public string PhaseLabel => phaseText != null ? phaseText.text : string.Empty;
        public float Fill => healthFill != null ? healthFill.fillAmount : 0f;

        public void Bind(GameUIController ui) => _ui = ui;

        /// <summary>Re-reads the texts on the next frame (language change).</summary>
        public void Refresh() => _shownLanguage = null;

        private void LateUpdate() => Tick(Time.time);

        /// <summary>One frame of the bar (LateUpdate; called directly by edit-mode tests).</summary>
        public void Tick(float now)
        {
            var player = _ui != null ? _ui.Player : null;
            var onHud = _ui != null && _ui.State == UIState.Hud; // hidden under menus, dialogue and the inventory window
            var boss = onHud && player != null && player.Root != null ? BossTargets.Find(player.Root.position, now, range) : null;
            if (boss == null)
            {
                Hide();
                return;
            }

            if (bar != null && !bar.activeSelf) bar.SetActive(true);
            var language = _ui.CurrentLanguage;
            var changedBoss = !ReferenceEquals(boss, _shown);
            var changedLanguage = _shownLanguage == null || !string.Equals(language, _shownLanguage);
            if (changedBoss || changedLanguage)
            {
                _shown = boss;
                _shownLanguage = language;
                _shownPhase = -1;
                _shownHealth = -1;
                if (nameText != null) nameText.text = string.IsNullOrEmpty(boss.NameKey) ? boss.DefaultName : _ui.Loc(boss.NameKey, boss.DefaultName);
            }

            var phase = Mathf.Max(1, boss.Phase);
            if (phase != _shownPhase)
            {
                _shownPhase = phase;
                if (phaseText != null) phaseText.text = _ui.Format("ui.boss.phase", "Phase {0}", phase);
            }

            var max = Mathf.Max(0f, boss.MaxHealth);
            var health = Mathf.Clamp(boss.Health, 0f, max);
            var roundedHealth = Mathf.CeilToInt(health);
            var roundedMax = Mathf.CeilToInt(max);
            if (roundedHealth != _shownHealth || roundedMax != _shownMax)
            {
                _shownHealth = roundedHealth;
                _shownMax = roundedMax;
                if (valueText != null) valueText.text = _ui.Format("ui.boss.health", "{0} / {1}", roundedHealth, roundedMax);
            }

            var fill = max > 0f ? health / max : 0f;
            if (healthFill != null && Mathf.Abs(fill - _shownFill) > 0.0005f)
            {
                _shownFill = fill;
                healthFill.fillAmount = fill;
            }
        }

        private void Hide()
        {
            _shown = null;
            _shownFill = -1f;
            if (bar != null && bar.activeSelf) bar.SetActive(false);
        }
    }
}

using UnityEngine;
using UnityEngine.UI;
using Voxelheim.Core;

namespace Voxelheim.UI
{
    /// <summary>
    /// Name, level and health of the active enemy, drawn above its head: the enemy hit last, otherwise the nearest one
    /// that chases or attacks the player (<see cref="CombatTargets.Pick"/>). Hidden when there is none or it is
    /// behind the camera. Display only.
    /// </summary>
    public sealed class HudTargetFrame : MonoBehaviour
    {
        [SerializeField] private RectTransform frame;
        [SerializeField] private Text nameText;
        [SerializeField] private Text levelText;
        [SerializeField] private Image healthFill;
        [SerializeField, Min(1f)] private float range = 22f;

        private GameUIController _ui;
        private Canvas _canvas;
        private ICombatTarget _shown;
        private float _nextTextRefresh;

        public ICombatTarget Target => _shown;

        public void Bind(GameUIController ui) => _ui = ui;

        private void LateUpdate()
        {
            var player = _ui != null ? _ui.Player : null;
            var onHud = _ui != null && _ui.State == UIState.Hud; // hidden under menus and the inventory window
            var target = onHud && player != null && player.Root != null ? CombatTargets.Pick(player.Root.position, Time.time, range) : null;
            // Bosses have the wide bar at the top (HudBossBar): never two bars for one enemy.
            if (target is IBossTarget) target = null;
            if (target == null || !Place(target))
            {
                Hide();
                return;
            }

            if (!frame.gameObject.activeSelf) frame.gameObject.SetActive(true);
            if (!ReferenceEquals(target, _shown) || Time.unscaledTime >= _nextTextRefresh)
            {
                _shown = target;
                _nextTextRefresh = Time.unscaledTime + 0.5f; // picks up a language change
                if (nameText != null) nameText.text = string.IsNullOrEmpty(target.NameKey) ? target.DefaultName : _ui.Loc(target.NameKey, target.DefaultName);
                if (levelText != null) levelText.text = _ui.Format("ui.hud.target_level", "Lv {0}", target.Level);
            }

            if (healthFill != null) healthFill.fillAmount = target.MaxHealth > 0f ? Mathf.Clamp01(target.Health / target.MaxHealth) : 0f;
        }

        private bool Place(ICombatTarget target)
        {
            if (_canvas == null) { var own = GetComponentInParent<Canvas>(); if (own != null) _canvas = own.rootCanvas; }
            var uiCamera = _canvas != null && _canvas.renderMode != RenderMode.ScreenSpaceOverlay ? _canvas.worldCamera : null;
            var worldCamera = uiCamera != null ? uiCamera : Camera.main;
            if (worldCamera == null || frame == null) return false;

            var screen = worldCamera.WorldToScreenPoint(target.LabelPosition);
            if (screen.z <= 0.1f) return false;
            var parent = (RectTransform)frame.parent;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screen, uiCamera, out var local)) return false;
            frame.anchoredPosition = local;
            return true;
        }

        private void Hide()
        {
            _shown = null;
            if (frame != null && frame.gameObject.activeSelf) frame.gameObject.SetActive(false);
        }
    }
}

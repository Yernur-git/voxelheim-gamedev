using UnityEngine;
using UnityEngine.UI;
using Voxelheim.Core;

namespace Voxelheim.UI
{
    /// <summary>
    /// HUD feedback, driven by the Core events the UI already reads:
    /// "+N XP" floating up from the XP bar (<see cref="IProgression.ProgressionChanged"/>), the level-up moment (a gold
    /// burst on the level badge and a banner, <see cref="IProgression.LeveledUp"/>, <see cref="SoundCueIds.LevelUp"/>),
    /// stacked pickup toasts with icon and count (<see cref="IWorldProgress.ResourceCollected"/>, merged per item,
    /// <see cref="SoundCueIds.Pickup"/>), a red screen-edge flash scaled by the damage and an HP bar shake
    /// (<see cref="IPlayerCharacter.VitalsChanged"/>) and quest banners (new quest / quest complete,
    /// <see cref="SoundCueIds.QuestUpdate"/> / <see cref="SoundCueIds.QuestComplete"/>).
    /// Strings are built when an event arrives, never per frame; every element is pooled and disabled when idle.
    /// Events are ignored while the HUD is hidden (menus, loading), and <see cref="ResetBaseline"/> runs when it is shown,
    /// so loading a save does not report its XP as a gain.
    /// </summary>
    public sealed class HudNotifications : MonoBehaviour
    {
        private const float XpDuration = 1.2f;
        private const float LevelDuration = 3.2f;
        private const float ToastDuration = 3f;
        private const float QuestDuration = 3.4f;
        private const float EdgeDuration = 0.45f;

        [Header("XP")]
        [SerializeField] private Text[] xpTexts = new Text[0];
        [SerializeField, Tooltip("Where the +XP texts start (canvas units, in their parent).")]
        private Vector2 xpOrigin;

        [Header("Level up")]
        [SerializeField] private CanvasGroup levelBanner;
        [SerializeField] private Text levelTitle;
        [SerializeField] private Text levelSubtitle;
        [SerializeField] private RectTransform levelBadge;
        [SerializeField] private Image badgeGlow;
        [SerializeField] private RectTransform[] sparkles = new RectTransform[0];

        [Header("Pickups")]
        [SerializeField] private CanvasGroup[] toasts = new CanvasGroup[0];
        [SerializeField] private Image[] toastIcons = new Image[0];
        [SerializeField] private Text[] toastTexts = new Text[0];
        [SerializeField, Min(1f)] private float toastSpacing = 46f;

        [Header("Damage")]
        [SerializeField] private Image damageEdge;
        [SerializeField] private UIBar healthBar;

        [Header("Quest")]
        [SerializeField] private CanvasGroup questBanner;
        [SerializeField] private Text questTitle;
        [SerializeField] private Text questBody;

        private GameUIController _ui;
        private IProgression _progression;
        private IWorldProgress _world;
        private IPlayerCharacter _player;

        private readonly float[] _xpTime = new float[8];
        private int _xpNext;
        private float _levelTime = -1f;
        private float[] _toastTime = new float[0];
        private string[] _toastIds = new string[0];
        private int[] _toastCounts = new int[0];
        private float[] _toastY = new float[0];
        private int _toastSerial;
        private int[] _toastOrder = new int[0];
        private float _questTime = -1f;
        private float _edgeTime = -1f;
        private float _edgeStrength;

        private bool _hasBaseline;
        private int _lastLevel;
        private int _lastXp;
        private int _lastToNext;
        private float _lastHealth = -1f;
        private string _lastQuestId;

        public bool LevelBannerVisible => levelBanner != null && levelBanner.gameObject.activeSelf;
        public int ActiveToasts
        {
            get
            {
                var n = 0;
                for (var i = 0; i < toasts.Length; i++)
                    if (toasts[i] != null && toasts[i].gameObject.activeSelf) n++;
                return n;
            }
        }

        public string LastXpText { get; private set; }
        public string ToastText(int index) => index < toastTexts.Length && toastTexts[index] != null ? toastTexts[index].text : null;
        public bool QuestBannerVisible => questBanner != null && questBanner.gameObject.activeSelf;
        public float EdgeAlpha => damageEdge != null && damageEdge.enabled ? damageEdge.color.a : 0f;

        public void Bind(GameUIController ui)
        {
            Unsubscribe();
            _ui = ui;
            _progression = ui.Progression;
            _world = ui.World;
            _player = ui.Player;
            if (_progression != null)
            {
                _progression.ProgressionChanged += OnProgressionChanged;
                _progression.LeveledUp += OnLeveledUp;
            }

            if (_world != null)
            {
                _world.ResourceCollected += OnResourceCollected;
                _world.QuestCompleted += OnQuestCompleted;
                _world.ObjectiveChanged += OnObjectiveChanged;
            }

            if (_player != null) _player.VitalsChanged += OnVitalsChanged;

            var n = toasts.Length;
            _toastTime = new float[n];
            _toastIds = new string[n];
            _toastCounts = new int[n];
            _toastY = new float[n];
            _toastOrder = new int[n];
            HideAll();
            ResetBaseline();
        }

        private void OnDestroy() => Unsubscribe();

        private void Unsubscribe()
        {
            if (_progression != null)
            {
                _progression.ProgressionChanged -= OnProgressionChanged;
                _progression.LeveledUp -= OnLeveledUp;
            }

            if (_world != null)
            {
                _world.ResourceCollected -= OnResourceCollected;
                _world.QuestCompleted -= OnQuestCompleted;
                _world.ObjectiveChanged -= OnObjectiveChanged;
            }

            if (_player != null) _player.VitalsChanged -= OnVitalsChanged;
            _progression = null;
            _world = null;
            _player = null;
        }

        /// <summary>Takes the current values as "nothing happened yet" (the HUD was shown, a game was loaded).</summary>
        public void ResetBaseline()
        {
            _hasBaseline = true;
            if (_progression != null)
            {
                var s = _progression.Snapshot;
                _lastLevel = s.Level;
                _lastXp = s.Xp;
                _lastToNext = s.XpToNextLevel;
            }

            _lastHealth = _player != null ? _player.Vitals.Health : -1f;
            _lastQuestId = _world != null && _world.CurrentObjective.HasObjective ? _world.CurrentObjective.QuestId : null;
        }

        /// <summary>Hides every notification at once (screen change, new game).</summary>
        public void HideAll()
        {
            foreach (var t in xpTexts)
                if (t != null) t.gameObject.SetActive(false);
            for (var i = 0; i < _xpTime.Length; i++) _xpTime[i] = -1f;
            if (levelBanner != null) levelBanner.gameObject.SetActive(false);
            if (badgeGlow != null) badgeGlow.enabled = false;
            foreach (var s in sparkles)
                if (s != null) s.gameObject.SetActive(false);
            if (levelBadge != null) levelBadge.localScale = Vector3.one;
            _levelTime = -1f;
            for (var i = 0; i < toasts.Length; i++)
            {
                if (toasts[i] != null) toasts[i].gameObject.SetActive(false);
                if (i < _toastTime.Length) _toastTime[i] = -1f;
            }

            if (questBanner != null) questBanner.gameObject.SetActive(false);
            _questTime = -1f;
            if (damageEdge != null) damageEdge.enabled = false;
            _edgeTime = -1f;
        }

        private bool Live => _ui != null && isActiveAndEnabled;

        // ---- events ------------------------------------------------------------------------------------

        private void OnProgressionChanged(ProgressionSnapshot s)
        {
            if (!Live || !_hasBaseline)
            {
                _lastLevel = s.Level;
                _lastXp = s.Xp;
                _lastToNext = s.XpToNextLevel;
                return;
            }

            var gain = 0;
            if (s.Level == _lastLevel) gain = s.Xp - _lastXp;
            else if (s.Level == _lastLevel + 1) gain = Mathf.Max(0, _lastToNext - _lastXp) + s.Xp;
            _lastLevel = s.Level;
            _lastXp = s.Xp;
            _lastToNext = s.XpToNextLevel;
            if (gain > 0) ShowXp(gain);
        }

        private void OnLeveledUp(int level)
        {
            if (!Live) return;
            ShowLevelUp(level);
        }

        private void OnResourceCollected(ItemStack stack)
        {
            if (!Live || stack.Quantity <= 0) return;
            ShowPickup(stack.ItemId, stack.Quantity);
        }

        private void OnQuestCompleted(string questId)
        {
            if (!Live) return;
            var name = string.IsNullOrEmpty(questId) ? string.Empty : _ui.Loc(LocalizationKeys.NameOf(questId), string.Empty);
            ShowQuest(_ui.Loc("ui.hud.quest_complete", "Quest complete"), name, SoundCueIds.QuestComplete);
        }

        private void OnObjectiveChanged(ObjectiveInfo info)
        {
            var questId = info.HasObjective ? info.QuestId : null;
            if (!Live)
            {
                _lastQuestId = questId;
                return;
            }

            if (questId == _lastQuestId || questId == null)
            {
                _lastQuestId = questId;
                return;
            }

            _lastQuestId = questId;
            ShowQuest(_ui.Loc("ui.hud.new_quest", "New quest"), _ui.Loc(info.TextKey, info.TextKey), SoundCueIds.QuestUpdate);
        }

        private void OnVitalsChanged(VitalsSnapshot v)
        {
            var before = _lastHealth;
            _lastHealth = v.Health;
            if (!Live || before < 0f || v.Health >= before || v.MaxHealth <= 0f) return;
            ShowDamage((before - v.Health) / v.MaxHealth);
        }

        // ---- show ------------------------------------------------------------------------------------

        public void ShowXp(int amount)
        {
            if (xpTexts.Length == 0) return;
            var i = _xpNext % xpTexts.Length;
            _xpNext++;
            var text = xpTexts[i];
            if (text == null) return;
            LastXpText = _ui != null ? _ui.Format("ui.hud.xp_gain", "+{0} XP", amount) : "+" + amount + " XP";
            text.text = LastXpText;
            text.gameObject.SetActive(true);
            _xpTime[i] = 0f;
            PoseXp(i);
        }

        public void ShowLevelUp(int level)
        {
            if (levelBanner != null)
            {
                levelBanner.gameObject.SetActive(true);
                if (levelTitle != null) levelTitle.text = _ui != null ? _ui.Loc("ui.hud.level_up", "Level up!") : "Level up!";
                if (levelSubtitle != null)
                    levelSubtitle.text = _ui != null ? _ui.Format("ui.hud.level_reached", "You reached level {0}", level) : level.ToString();
            }

            if (badgeGlow != null) badgeGlow.enabled = true;
            foreach (var s in sparkles)
                if (s != null) s.gameObject.SetActive(true);
            _levelTime = 0f;
            SoundCues.Play(SoundCueIds.LevelUp);
            PoseLevel();
        }

        public void ShowPickup(string itemId, int quantity)
        {
            if (toasts.Length == 0 || _ui == null) return;
            var slot = -1;
            for (var i = 0; i < toasts.Length; i++)
            {
                if (_toastTime[i] >= 0f && _toastIds[i] == itemId)
                {
                    slot = i;
                    break;
                }
            }

            if (slot < 0)
            {
                // A free toast, or the oldest one.
                var oldest = int.MaxValue;
                for (var i = 0; i < toasts.Length; i++)
                {
                    if (_toastTime[i] < 0f)
                    {
                        slot = i;
                        break;
                    }

                    if (_toastOrder[i] < oldest)
                    {
                        oldest = _toastOrder[i];
                        slot = i;
                    }
                }

                _toastCounts[slot] = 0;
                _toastIds[slot] = itemId;
                _toastY[slot] = -toastSpacing;
            }

            _toastCounts[slot] += quantity;
            _toastTime[slot] = 0f;
            _toastOrder[slot] = ++_toastSerial;
            if (slot < toastIcons.Length && toastIcons[slot] != null)
            {
                var icon = _ui.ItemIcon(itemId);
                toastIcons[slot].sprite = icon;
                toastIcons[slot].enabled = icon != null;
            }

            if (slot < toastTexts.Length && toastTexts[slot] != null)
                toastTexts[slot].text = _ui.Format("ui.hud.pickup", "+{0} {1}", _toastCounts[slot], _ui.ItemName(itemId));
            if (toasts[slot] != null) toasts[slot].gameObject.SetActive(true);
            SoundCues.Play(SoundCueIds.Pickup);
            PoseToasts(0f);
        }

        public void ShowQuest(string title, string body, string cue)
        {
            if (questBanner == null) return;
            questBanner.gameObject.SetActive(true);
            if (questTitle != null) questTitle.text = title;
            if (questBody != null)
            {
                questBody.text = body;
                questBody.gameObject.SetActive(!string.IsNullOrEmpty(body));
            }

            _questTime = 0f;
            SoundCues.Play(cue);
            PoseQuest();
        }

        /// <summary>Damage taken, as a fraction of max health: a red edge flash (stronger for bigger hits) and a bar shake.</summary>
        public void ShowDamage(float fraction)
        {
            _edgeStrength = Mathf.Clamp(0.25f + fraction * 2.5f, 0.25f, 0.85f);
            _edgeTime = 0f;
            if (damageEdge != null) damageEdge.enabled = true;
            if (healthBar != null) healthBar.Shake(4f + fraction * 30f);
            PoseEdge();
        }

        // ---- animation -----------------------------------------------------------------------------------

        private void Update() => Tick(Time.unscaledDeltaTime);

        /// <summary>Advances every running notification (also used by editor previews).</summary>
        public void Tick(float dt)
        {
            for (var i = 0; i < xpTexts.Length && i < _xpTime.Length; i++)
            {
                if (_xpTime[i] < 0f) continue;
                _xpTime[i] += dt;
                if (_xpTime[i] >= XpDuration)
                {
                    _xpTime[i] = -1f;
                    if (xpTexts[i] != null) xpTexts[i].gameObject.SetActive(false);
                    continue;
                }

                PoseXp(i);
            }

            if (_levelTime >= 0f)
            {
                _levelTime += dt;
                if (_levelTime >= LevelDuration)
                {
                    _levelTime = -1f;
                    if (levelBanner != null) levelBanner.gameObject.SetActive(false);
                    if (badgeGlow != null) badgeGlow.enabled = false;
                    foreach (var s in sparkles)
                        if (s != null) s.gameObject.SetActive(false);
                    if (levelBadge != null) levelBadge.localScale = Vector3.one;
                }
                else PoseLevel();
            }

            var anyToast = false;
            for (var i = 0; i < toasts.Length; i++)
            {
                if (_toastTime[i] < 0f) continue;
                _toastTime[i] += dt;
                if (_toastTime[i] >= ToastDuration)
                {
                    _toastTime[i] = -1f;
                    _toastIds[i] = null;
                    if (toasts[i] != null) toasts[i].gameObject.SetActive(false);
                    continue;
                }

                anyToast = true;
            }

            if (anyToast) PoseToasts(dt);

            if (_questTime >= 0f)
            {
                _questTime += dt;
                if (_questTime >= QuestDuration)
                {
                    _questTime = -1f;
                    questBanner.gameObject.SetActive(false);
                }
                else PoseQuest();
            }

            if (_edgeTime >= 0f)
            {
                _edgeTime += dt;
                if (_edgeTime >= EdgeDuration)
                {
                    _edgeTime = -1f;
                    if (damageEdge != null) damageEdge.enabled = false;
                }
                else PoseEdge();
            }
        }

        private void PoseXp(int i)
        {
            var text = xpTexts[i];
            var t = _xpTime[i] / XpDuration;
            var rt = text.rectTransform;
            rt.anchoredPosition = xpOrigin + new Vector2(0f, 10f + UIMotion.EaseOut(t) * 46f);
            var c = text.color;
            c.a = t < 0.7f ? 1f : 1f - (t - 0.7f) / 0.3f;
            text.color = c;
        }

        private void PoseLevel()
        {
            var t = _levelTime;
            if (levelBanner != null)
            {
                var a = t < UIMotion.Slow ? UIMotion.EaseOut(t / UIMotion.Slow) : t > LevelDuration - 0.4f ? (LevelDuration - t) / 0.4f : 1f;
                levelBanner.alpha = a;
                var s = t < 0.3f ? Mathf.LerpUnclamped(0.7f, 1f, UIMotion.EaseOutBack(t / 0.3f)) : 1f;
                levelBanner.transform.localScale = new Vector3(s, s, 1f);
            }

            if (levelBadge != null)
            {
                var pop = t < 0.45f ? 1f + 0.35f * Mathf.Sin(t / 0.45f * Mathf.PI) : 1f;
                levelBadge.localScale = new Vector3(pop, pop, 1f);
            }

            if (badgeGlow != null)
            {
                var g = t < 1.2f ? 1f - t / 1.2f : 0f;
                var c = badgeGlow.color;
                c.a = g;
                badgeGlow.color = c;
                badgeGlow.rectTransform.localScale = Vector3.one * (1f + t * 0.8f);
                badgeGlow.enabled = g > 0f;
            }

            for (var i = 0; i < sparkles.Length; i++)
            {
                var s = sparkles[i];
                if (s == null) continue;
                var k = Mathf.Clamp01(t / 0.9f);
                var angle = (i / (float)sparkles.Length) * Mathf.PI * 2f + 0.4f;
                var r = 18f + UIMotion.EaseOut(k) * 46f;
                s.anchoredPosition = new Vector2(Mathf.Cos(angle) * r, Mathf.Sin(angle) * r);
                var size = (1f - k) * 1.2f;
                s.localScale = new Vector3(size, size, 1f);
                if (k >= 1f && s.gameObject.activeSelf) s.gameObject.SetActive(false);
            }
        }

        private void PoseToasts(float dt)
        {
            // Newest at the bottom, older ones move up.
            for (var i = 0; i < toasts.Length; i++)
            {
                if (_toastTime[i] < 0f || toasts[i] == null) continue;
                var rank = 0;
                for (var j = 0; j < toasts.Length; j++)
                    if (j != i && _toastTime[j] >= 0f && _toastOrder[j] > _toastOrder[i]) rank++;
                var targetY = rank * toastSpacing;
                _toastY[i] = dt > 0f ? Mathf.Lerp(_toastY[i], targetY, 1f - Mathf.Exp(-dt * 14f)) : targetY;
                var t = _toastTime[i];
                var slide = t < UIMotion.Normal ? UIMotion.EaseOut(t / UIMotion.Normal) : 1f;
                var rt = (RectTransform)toasts[i].transform;
                rt.anchoredPosition = new Vector2(-24f * (1f - slide), _toastY[i]);
                toasts[i].alpha = t > ToastDuration - 0.5f ? (ToastDuration - t) / 0.5f : slide;
            }
        }

        private void PoseQuest()
        {
            var t = _questTime;
            questBanner.alpha = t < UIMotion.Slow ? UIMotion.EaseOut(t / UIMotion.Slow) : t > QuestDuration - 0.5f ? (QuestDuration - t) / 0.5f : 1f;
            var y = t < UIMotion.Slow ? (1f - UIMotion.EaseOut(t / UIMotion.Slow)) * 16f : 0f;
            ((RectTransform)questBanner.transform).anchoredPosition = new Vector2(0f, y + questBannerY);
        }

        /// <summary>Resting y of the quest banner (set by the builder through its RectTransform).</summary>
        [SerializeField] private float questBannerY = -150f;

        private void PoseEdge()
        {
            if (damageEdge == null) return;
            var t = _edgeTime / EdgeDuration;
            var c = damageEdge.color;
            c.a = _edgeStrength * (t < 0.15f ? t / 0.15f : 1f - (t - 0.15f) / 0.85f);
            damageEdge.color = c;
        }
    }
}

#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Voxelheim.Core;

namespace Voxelheim.Player.PlayModeTests
{
    /// <summary>
    /// Final-polish mobile controls (MobileControls.prefab): multitouch ownership (each finger owns its control),
    /// the joystick + attack and joystick + camera drag combinations, raycast routing (buttons above the camera area),
    /// hiding under menus, button scale from ControlSettings, safe area and camera sensitivity.
    /// Fingers are simulated with PointerEventData (distinct pointerIds) sent to the controls; the controls write to a
    /// virtual gamepad that is read back after a manual InputSystem update (focus ignored in batch mode).
    /// </summary>
    public class MobileControlsPlayTests
    {
        private const string PrefabPath = "Assets/_Project/Player/Prefabs/MobileControls.prefab";

        private GameObject _controls;
        private GameObject _eventSystem;
        private InputSettings.UpdateMode _updateMode;
        private InputSettings.BackgroundBehavior _background;
        private InputSettings.EditorInputBehaviorInPlayMode _editorBehaviour;

        private FloatingJoystick Stick => _controls.GetComponentInChildren<FloatingJoystick>(true);
        private MobileActionButton Button(string name) => _controls.GetComponentsInChildren<MobileActionButton>(true).First(b => b.name == name);
        private TouchLookArea Look => _controls.GetComponentInChildren<TouchLookArea>(true);
        private MobileControlsHub Hub => _controls.GetComponent<MobileControlsHub>();

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            var settings = InputSystem.settings;
            _updateMode = settings.updateMode;
            _background = settings.backgroundBehavior;
            _editorBehaviour = settings.editorInputBehaviorInPlayMode;
            settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;

            Time.timeScale = 1f;
            ControlSettings.ResetToDefaults();
            MobileSafeArea.Simulated = null;
            _eventSystem = new GameObject("EventSystem", typeof(EventSystem));
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Assert.IsNotNull(prefab, PrefabPath);
            _controls = Object.Instantiate(prefab);
            _controls.GetComponent<MobileControlsVisibility>().SetMode(MobileControlsVisibility.Mode.AlwaysShow);
            yield return null;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.timeScale = 1f;
            ControlSettings.ResetToDefaults();
            MobileSafeArea.Simulated = null;
            if (_controls != null) Object.Destroy(_controls);
            if (_eventSystem != null) Object.Destroy(_eventSystem);
            yield return null;
            var settings = InputSystem.settings;
            settings.updateMode = _updateMode;
            settings.backgroundBehavior = _background;
            settings.editorInputBehaviorInPlayMode = _editorBehaviour;
        }

        private static Vector2 ScreenCenter(RectTransform rt) => RectTransformUtility.WorldToScreenPoint(null, rt.TransformPoint(rt.rect.center));

        private static PointerEventData Finger(int id, Vector2 position) =>
            new PointerEventData(EventSystem.current) { pointerId = id, position = position, pressPosition = position };

        private static void Down(Component target, PointerEventData e) => ExecuteEvents.Execute(target.gameObject, e, ExecuteEvents.pointerDownHandler);
        private static void Drag(Component target, PointerEventData e) => ExecuteEvents.Execute(target.gameObject, e, ExecuteEvents.dragHandler);
        private static void Up(Component target, PointerEventData e) => ExecuteEvents.Execute(target.gameObject, e, ExecuteEvents.pointerUpHandler);

        private Gamepad Pad => (Gamepad)Stick.control.device;

        private Vector2 ZonePoint(float u, float v)
        {
            var zone = (RectTransform)Stick.transform;
            var r = zone.rect;
            return RectTransformUtility.WorldToScreenPoint(null, zone.TransformPoint(new Vector2(r.xMin + r.width * u, r.yMin + r.height * v)));
        }

        /// <summary>Screen pixels of one canvas unit (the stick range is in canvas units).</summary>
        private float CanvasScale => _controls.GetComponent<Canvas>().scaleFactor;

        [UnityTest]
        public IEnumerator Joystick_and_attack_are_held_by_two_fingers_at_once()
        {
            var stick = Stick;
            var attack = Button("AttackSlotButton");
            Assert.AreEqual(0, attack.CombatSlot, "attack = combat slot 1");
            Assert.AreEqual("<Gamepad>/buttonWest", attack.controlPath);
            Assert.AreEqual("<Gamepad>/leftStick", stick.controlPath);

            // finger 0 lands in the move zone: the stick appears under it, then the thumb slides right
            var start = ZonePoint(0.4f, 0.4f);
            var f0 = Finger(0, start);
            Down(stick, f0);
            Assert.IsTrue(stick.IsHeld);
            Assert.Less(Vector2.Distance(start, ScreenCenter(stick.StickBase)), 1.5f, "the stick base jumps under the thumb");
            f0.position = start + new Vector2(stick.MovementRange * CanvasScale * 1.5f, 0f);
            Drag(stick, f0);
            Assert.Greater(stick.Value.x, 0.95f, "full right");

            // finger 1 presses attack while finger 0 keeps steering
            var f1 = Finger(1, ScreenCenter((RectTransform)attack.transform));
            Down(attack, f1);
            InputSystem.Update();
            Assert.IsTrue(attack.IsPressed);
            Assert.Greater(Pad.leftStick.ReadValue().x, 0.9f, "virtual stick still right");
            Assert.IsTrue(Pad.buttonWest.isPressed, "virtual West (slot 1) down");

            // a third finger touching the zone does not take the stick; its lift does not release it
            var f2 = Finger(2, ZonePoint(0.1f, 0.1f));
            Down(stick, f2);
            Up(stick, f2);
            Assert.IsTrue(stick.IsHeld);
            Assert.AreEqual(0, stick.PointerId);
            // nor does a second finger on the attack button release it
            var f3 = Finger(3, f1.position);
            Down(attack, f3);
            Up(attack, f3);
            Assert.IsTrue(attack.IsPressed);
            Assert.AreEqual(1, attack.PointerId);

            Up(attack, f1);
            InputSystem.Update();
            Assert.IsFalse(Pad.buttonWest.isPressed, "attack released by its own finger");
            Assert.Greater(Pad.leftStick.ReadValue().x, 0.9f, "the stick is untouched by the attack finger");

            Up(stick, f0);
            InputSystem.Update();
            Assert.IsFalse(stick.IsHeld);
            Assert.AreEqual(Vector2.zero, Pad.leftStick.ReadValue());
            yield return null;
        }

        [UnityTest]
        public IEnumerator Joystick_and_camera_drag_work_together()
        {
            var stick = Stick;
            var look = Look;
            var f0 = Finger(0, ZonePoint(0.5f, 0.5f));
            Down(stick, f0);
            f0.position += new Vector2(0f, stick.MovementRange * CanvasScale);
            Drag(stick, f0);
            Assert.Greater(stick.Value.y, 0.9f);

            var lookRect = (RectTransform)look.transform;
            var f1 = Finger(1, ScreenCenter(lookRect));
            Down(look, f1);
            f1.delta = new Vector2(30f, -5f);
            f1.position += f1.delta;
            Drag(look, f1);
            // the camera finger's drag reaches the stick too (same drag pass): it must not move it
            Drag(stick, f1);
            Assert.AreEqual(1, look.PointerId);
            Assert.Greater(stick.Value.y, 0.9f, "the stick follows only its own finger");
            var delta = look.ConsumeDelta();
            Assert.AreEqual(30f, delta.x, 0.01f, "camera turned by the second finger");

            Up(look, f1);
            Assert.IsTrue(stick.IsHeld, "lifting the camera finger keeps the stick");
            Up(stick, f0);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Buttons_win_over_the_camera_area_and_the_zone_takes_free_left_touches()
        {
            var raycaster = _controls.GetComponent<GraphicRaycaster>();
            var hits = new List<RaycastResult>();
            foreach (var b in _controls.GetComponentsInChildren<MobileActionButton>(false))
            {
                hits.Clear();
                raycaster.Raycast(Finger(0, ScreenCenter((RectTransform)b.transform)), hits);
                Assert.IsNotEmpty(hits, b.name);
                Assert.IsTrue(hits[0].gameObject.transform.IsChildOf(b.transform), $"{b.name}: top hit is {hits[0].gameObject.name}");
            }

            hits.Clear();
            raycaster.Raycast(Finger(0, ZonePoint(0.3f, 0.3f)), hits);
            Assert.AreEqual(Stick.gameObject, hits[0].gameObject, "free left area starts the stick");

            hits.Clear();
            var free = new Vector2(Screen.width * 0.6f, Screen.height * 0.6f);
            raycaster.Raycast(Finger(0, free), hits);
            Assert.AreEqual(Look.gameObject, hits[0].gameObject, "free right area turns the camera");
            yield return null;
        }

        [UnityTest]
        public IEnumerator Controls_step_aside_while_a_menu_pauses_the_game()
        {
            var stick = Stick;
            var group = _controls.transform.Find("Controls").GetComponent<CanvasGroup>();
            var visibility = _controls.GetComponent<MobileControlsVisibility>();
            var f0 = Finger(0, ZonePoint(0.5f, 0.5f));
            Down(stick, f0);
            f0.position += new Vector2(stick.MovementRange * CanvasScale, 0f);
            Drag(stick, f0);
            var attack = Button("AttackSlotButton");
            Down(attack, Finger(1, ScreenCenter((RectTransform)attack.transform)));

            Time.timeScale = 0f; // inventory / pause / dialogue ...
            yield return null;
            Assert.IsTrue(visibility.IsBlockedByMenu);
            Assert.IsFalse(group.blocksRaycasts, "no touches go to the controls under a menu");
            Assert.IsFalse(stick.IsHeld, "the stick lets go");
            Assert.IsFalse(attack.IsPressed, "held buttons let go");
            InputSystem.Update();
            Assert.AreEqual(Vector2.zero, Pad.leftStick.ReadValue());
            yield return new WaitForSecondsRealtime(0.4f); // the fade runs on real time (the game is paused)
            Assert.Less(group.alpha, 0.05f, "faded out");

            Time.timeScale = 1f;
            yield return new WaitForSecondsRealtime(0.4f);
            Assert.IsFalse(visibility.IsBlockedByMenu);
            Assert.IsTrue(group.blocksRaycasts);
            Assert.Greater(group.alpha, 0.95f, "back");
        }

        [Test]
        public void Menu_detection_rules()
        {
            Assert.IsTrue(MobileControlsVisibility.IsMenuOpen(0f, false), "paused by a menu");
            Assert.IsTrue(MobileControlsVisibility.IsMenuOpen(1f, true), "main menu camp");
            Assert.IsFalse(MobileControlsVisibility.IsMenuOpen(1f, false));
        }

        [UnityTest]
        public IEnumerator Button_scale_follows_the_settings()
        {
            var hub = Hub;
            var cluster = hub.Clusters[0];
            var attack = (RectTransform)Button("AttackSlotButton").transform;
            var before = attack.rect.width * attack.lossyScale.x;
            ControlSettings.Apply(ControlSettings.CameraSensitivity, 1.3f);
            yield return null;
            Assert.AreEqual(1.3f, cluster.localScale.x, 1e-4f);
            Assert.AreEqual(1.3f, hub.Joystick.Scale, 1e-4f);
            Assert.AreEqual(before * 1.3f, attack.rect.width * attack.lossyScale.x, 0.5f, "attack drawn 30 % bigger");
            Assert.AreEqual(1f, cluster.pivot.x, 1e-4f, "the cluster grows from the screen corner");
            Assert.AreEqual(0f, cluster.pivot.y, 1e-4f);

            // the stick travel grows with the stick
            var stick = Stick;
            var f0 = Finger(0, ZonePoint(0.5f, 0.5f));
            Down(stick, f0);
            f0.position += new Vector2(stick.MovementRange * CanvasScale, 0f);
            Drag(stick, f0);
            Assert.AreEqual(1f / 1.3f, stick.Value.x, 0.08f, "same finger travel = less deflection on a bigger stick");
            Up(stick, f0);
            ControlSettings.Apply(ControlSettings.CameraSensitivity, 0.75f);
            yield return null;
            Assert.AreEqual(0.75f, cluster.localScale.x, 1e-4f);
        }

        [UnityTest]
        public IEnumerator Controls_stay_inside_the_safe_area_without_overlapping()
        {
            // a notch on the left and a gesture bar at the bottom (normalized screen rect)
            var safe = Rect.MinMaxRect(0.06f, 0.05f, 0.97f, 1f);
            MobileSafeArea.Simulated = safe;
            ControlSettings.Apply(ControlSettings.CameraSensitivity, ControlSettings.MaxButtonScale);
            yield return null;
            yield return null;
            var area = new Rect(safe.x * Screen.width, safe.y * Screen.height, safe.width * Screen.width, safe.height * Screen.height);
            var faces = new List<(string, Rect)>();
            foreach (var b in _controls.GetComponentsInChildren<MobileActionButton>(true))
            {
                var face = b.Face;
                var corners = new Vector3[4];
                face.GetWorldCorners(corners);
                var r = Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
                Assert.IsTrue(area.Contains(r.min) && area.Contains(r.max), $"{b.name} {r} inside the safe area {area}");
                faces.Add((b.name, r));
            }

            for (var i = 0; i < faces.Count; i++)
            for (var j = i + 1; j < faces.Count; j++)
            {
                var (na, a) = faces[i];
                var (nb, b) = faces[j];
                var gap = Vector2.Distance(a.center, b.center) - (a.width + b.width) * 0.5f;
                Assert.Greater(gap, 0f, $"{na} and {nb} do not overlap even at the biggest button scale");
            }

            var stickBase = Stick.StickBase;
            var sc = new Vector3[4];
            stickBase.GetWorldCorners(sc);
            Assert.GreaterOrEqual(sc[0].x, area.xMin - 0.5f, "stick right of the notch");
            Assert.GreaterOrEqual(sc[0].y, area.yMin - 0.5f, "stick above the gesture bar");
        }

        [Test]
        public void Safe_area_is_normalized_and_clamped()
        {
            var r = MobileSafeArea.Normalized(new Rect(132f, 0f, 2268f - 132f, 1080f), new Vector2(2400f, 1080f));
            Assert.AreEqual(0.055f, r.xMin, 1e-3f);
            Assert.AreEqual(0.945f, r.xMax, 1e-3f);
            Assert.AreEqual(new Rect(0f, 0f, 1f, 1f), MobileSafeArea.Normalized(new Rect(0f, 0f, 0f, 0f), new Vector2(2400f, 1080f)));
        }

        [UnityTest]
        public IEnumerator Camera_sensitivity_follows_the_settings()
        {
            var go = new GameObject("Cam", typeof(Camera));
            var cam = go.AddComponent<ThirdPersonCamera>();
            try
            {
                yield return null;
                Assert.AreEqual(1f, cam.Sensitivity, 1e-4f);
                ControlSettings.Apply(2f, ControlSettings.ButtonScale);
                Assert.AreEqual(2f, cam.Sensitivity, 1e-4f);
            }
            finally
            {
                Object.Destroy(go);
            }
        }

        [UnityTest]
        public IEnumerator Slot_buttons_show_the_slot_icon_and_cooldown()
        {
            var slots = new FakeSlots();
            Hub.SetSlots(slots);
            var attack = Button("AttackSlotButton");
            var magic = Button("MagicSlotButton");
            slots.States[0] = new CombatSlotState { Id = "item.hunter_axe", Kind = CombatSlotKind.Weapon, Owned = true, EnoughMana = true, CooldownDuration = 1f, CooldownRemaining = 0.5f };
            slots.States[1] = new CombatSlotState { Id = "spell.heal", Kind = CombatSlotKind.Spell, Owned = true, EnoughMana = false };
            Hub.Refresh();
            Assert.AreEqual("mc_icon_axe", attack.Icon.sprite.name, "weapon family icon");
            Assert.AreEqual("mc_icon_heal", magic.Icon.sprite.name);
            Assert.IsTrue(attack.Cooldown.enabled);
            Assert.AreEqual(0.5f, attack.Cooldown.fillAmount, 0.01f);
            Assert.IsFalse(magic.Ready, "no mana: dimmed");
            yield return null;
        }

        private sealed class FakeSlots : ICombatSlots
        {
            public readonly CombatSlotState[] States = new CombatSlotState[2];
            public int Count => 2;
            public CombatSlotState GetState(int slot) => States[slot];
            public IReadOnlyList<string> KnownSpellIds => new string[0];
            public bool TryGetSpellInfo(string spellId, out CombatSlotState info)
            {
                info = default;
                return false;
            }

            public bool CanAssign(string id) => false;
            public bool TryAssign(int slot, string id) => false;
            public void RequestUse(int slot) { }
#pragma warning disable 67
            public event System.Action SlotsChanged;
#pragma warning restore 67
        }
    }
}
#endif

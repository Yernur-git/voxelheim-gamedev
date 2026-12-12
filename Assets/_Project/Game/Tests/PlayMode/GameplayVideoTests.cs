#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using Voxelheim.Combat;
using Voxelheim.Core;
using Voxelheim.Enemies;
using Voxelheim.Player;
using Voxelheim.Services;
using Voxelheim.UI;
using Voxelheim.World;
using Object = UnityEngine.Object;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace Voxelheim.Game.PlayModeTests
{
    /// <summary>
    /// Recorder for the defense videos of Game.unity (the [UnityTest]s run only with VOXELHEIM_GAME_VIDEO = an output
    /// folder; each video writes into its own subfolder). Fixed 30 fps game time (Time.captureFramerate); each frame is
    /// the game camera (with post) plus every screen-space canvas composited on top (the canvases are placed in front of
    /// the same camera and rendered without post over black and over white, which gives their alpha). While recording,
    /// the game camera renders into a texture of the video size, so every camera-pixel position (damage numbers, the
    /// target frame, the on-screen controls, the camp's hero taps) is in video pixels. Writes f00000.jpg..., PNG stills
    /// and markers.txt ("frame|caption" per segment) for the ffmpeg captions.
    /// Input: a virtual gamepad and keyboard (the same actions the game binds), a virtual mouse in the menu, a virtual
    /// touchscreen on the phone layout (fingers on the on-screen controls; see <see cref="FingerDown"/>).
    /// </summary>
    public partial class GameLoopPlayTests
    {
        private const int VideoFps = 30;
        private string _videoDir;
        private int _videoFrames;
        private bool _recording;
        private string _castStill; // Fight saves this still shortly after it casts _castSpell (slot 2)
        private string _castSpell = CombatIds.Fireball;
        private int _castFrame = -1;
        private bool _videoPaused; // waiting off camera (e.g. for enemies to respawn): no frames are written
        private int _rw = 1920, _rh = 1080;
        private RenderTexture _rtScreen, _rtWorld, _rtBlack, _rtWhite;
        private Texture2D _tOut;
        private readonly StringBuilder _markers = new StringBuilder();
        private readonly List<(Canvas, CanvasState)> _placed = new List<(Canvas, CanvasState)>();
        private GamepadState _padState;
        private Touchscreen _touch;
        private Mouse _mouse;
        private int _uiLayer;
        private VideoHook _hook;
        private bool _realTouch = true;

        // ------------------------------------------------------------------ session

        private static string VideoRootOrIgnore()
        {
            var root = Environment.GetEnvironmentVariable("VOXELHEIM_GAME_VIDEO");
            if (string.IsNullOrEmpty(root)) Assert.Ignore("defense recording: set VOXELHEIM_GAME_VIDEO to an output folder");
            return root;
        }

        /// <summary>
        /// Loads Game.unity with the save redirected to a temp folder, runs <paramref name="body"/> and restores the input
        /// settings, the canvases and the camera. <paramref name="startGame"/>: a new game with <paramref name="race"/> is
        /// started (through the race select's confirm) before the body; otherwise the body starts in the main menu.
        /// </summary>
        private IEnumerator VideoSession(string root, string name, string race, bool startGame, Func<IEnumerator> body)
        {
            _videoDir = Path.Combine(root, name);
            Directory.CreateDirectory(_videoDir);
            foreach (var f in Directory.GetFiles(_videoDir, "f*.jpg").Concat(Directory.GetFiles(_videoDir, "*.png"))) File.Delete(f);
            _videoFrames = 0;
            _recording = false;
            _markers.Clear();
            _placed.Clear();
            _errors.Clear();
            _warnings.Clear();
            _race = race;
            _rw = 1920;
            _rh = 1080;
            _realTouch = true;

            var settings = InputSystem.settings;
            var updateMode = settings.updateMode;
            var background = settings.backgroundBehavior;
            var editorBehaviour = settings.editorInputBehaviorInPlayMode;
            var tempDir = Path.Combine(Path.GetTempPath(), "VoxelheimVideo_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            Application.logMessageReceived += OnLog;
            try
            {
                settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
                settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                _pad = InputSystem.AddDevice<Gamepad>("VideoPad");
                _kb = InputSystem.AddDevice<Keyboard>("VideoKeyboard");
                yield return LoadScene(tempDir);
                _loc.Service.SetLanguage(Languages.Russian);
                Log($"VIDEO {name}: screen {Screen.width}x{Screen.height}, race {race}");
                Time.captureFramerate = VideoFps;
                if (startGame) yield return StartGameQuiet(race);
                yield return body();

                StopRecording();
                Time.captureFramerate = 0;
                File.WriteAllText(Path.Combine(_videoDir, "markers.txt"), _markers.ToString(), new UTF8Encoding(false));
                Debug.Log($"GAME_VIDEO {name} frames={_videoFrames} fps={VideoFps} dir={_videoDir}\n{_markers}");
                Log($"warnings ({_warnings.Count}): {string.Join(" | ", _warnings.Distinct().Take(20))}");
                Assert.IsEmpty(_errors, "no error log or exception while recording");
            }
            finally
            {
                StopRecording();
                Time.captureFramerate = 0;
                UILayoutMode.ForceTouch = null;
                MobileSafeArea.Simulated = null;
                Application.logMessageReceived -= OnLog;
                if (_hook != null) Object.Destroy(_hook.gameObject);
                _hook = null;
                foreach (var (canvas, state) in _placed)
                {
                    if (canvas != null) state.Restore();
                }

                _placed.Clear();
                if (_cam != null)
                {
                    _cam.targetTexture = null;
                    _cam.ResetAspect();
                }

                if (_save != null) _save.EndSession();
                Time.timeScale = 1f;
                foreach (var d in new InputDevice[] { _pad, _kb, _touch, _mouse })
                {
                    if (d != null && d.added) InputSystem.RemoveDevice(d);
                }

                _touch = null;
                _mouse = null;
                settings.updateMode = updateMode;
                settings.backgroundBehavior = background;
                settings.editorInputBehaviorInPlayMode = editorBehaviour;
                DestroyTargets();
                try
                {
                    Directory.Delete(tempDir, true);
                }
                catch (IOException)
                {
                }
            }
        }

        /// <summary>New game through the race select (Play, card, confirm); waits for the HUD (the camp's start transition).</summary>
        private IEnumerator StartGameQuiet(string race)
        {
            Click(Field<Button>(Field<MainMenuScreen>(_ui, "mainMenu"), "newGameButton"));
            yield return Frame();
            var raceScreen = Field<RaceSelectScreen>(_ui, "raceSelect");
            var index = _prog.Races.Select(r => r.RaceId).ToList().IndexOf(race);
            Click(raceScreen.GetComponentsInChildren<RaceCardView>(true).Single(c => c.name == "RaceCard" + index).Button);
            Click(Field<Button>(raceScreen, "confirmButton"));
            yield return FramesUntil(() => _ui.State == UIState.Hud, 300);
            Assert.AreEqual(UIState.Hud, _ui.State, "the game started");
            Assert.AreEqual(race, _prog.Snapshot.RaceId);
            yield return Frames(45); // the camp fade and the HUD intro
        }

        /// <summary>A second character in the same session: the race select opens and the new race is confirmed at once.</summary>
        private IEnumerator RestartAs(string race)
        {
            _save.EndSession();
            _ui.ShowState(UIState.RaceSelect);
            _ui.ConfirmRace(race);
            _race = race;
            yield return Frame();
            Assert.AreEqual(UIState.Hud, _ui.State);
            Assert.AreEqual(race, _prog.Snapshot.RaceId);
            yield return Frames(10);
        }

        /// <summary>A caption from this frame on; <paramref name="position"/>: top, mid (below a screen title) or bottom.</summary>
        private void Mark(string caption, string position = "top")
        {
            _markers.AppendLine($"{_videoFrames}|{caption}|{position}");
            Log($"VIDEO '{caption}' at frame {_videoFrames}");
        }

        // ------------------------------------------------------------------ driving

        /// <summary>One frame with the current pad state (stick/look held, buttons for this frame only).</summary>
        private IEnumerator Frame()
        {
            InputSystem.QueueStateEvent(_pad, _padState);
            InputSystem.Update();
            yield return null;
            _padState.buttons = 0;
        }

        private IEnumerator Frames(int count)
        {
            _padState = new GamepadState();
            for (var i = 0; i < count; i++) yield return Frame();
        }

        private IEnumerator FramesUntil(Func<bool> condition, int maxFrames)
        {
            for (var i = 0; i < maxFrames && !condition(); i++) yield return Frame();
        }

        private IEnumerator Press(GamepadButton button)
        {
            _padState = new GamepadState().WithButton(button);
            yield return Frame();
            _padState = new GamepadState();
            yield return Frame();
        }

        private IEnumerator PressKey(Key key)
        {
            InputSystem.QueueStateEvent(_kb, new KeyboardState(key));
            yield return Frame();
            InputSystem.QueueStateEvent(_kb, new KeyboardState());
            yield return Frame();
        }

        /// <summary>Stick towards <paramref name="direction"/> (camera relative) and the camera turned after it.</summary>
        private void Steer(Vector3 direction, float speed, Vector3 lookAt, float lookGain = 0.55f)
        {
            var (stick, turn) = SteerValues(direction, speed, lookAt);
            _padState.leftStick = stick;
            _padState.rightStick = new Vector2(turn * lookGain, 0f);
        }

        /// <summary>Camera-relative stick for a world direction, and the camera turn (-1..1) towards <paramref name="lookAt"/>.</summary>
        private (Vector2 stick, float turn) SteerValues(Vector3 direction, float speed, Vector3 lookAt)
        {
            var orbit = _cam.GetComponent<ThirdPersonCamera>();
            var fwd = orbit.PlanarForward;
            var right = Vector3.Cross(Vector3.up, fwd);
            direction.y = 0f;
            var stick = direction.sqrMagnitude > 1e-4f ? direction.normalized * speed : Vector3.zero;
            var look = lookAt - _player.transform.position;
            look.y = 0f;
            var angle = look.sqrMagnitude > 0.01f ? Vector3.SignedAngle(fwd, look, Vector3.up) : 0f;
            return (new Vector2(Vector3.Dot(stick, right), Vector3.Dot(stick, fwd)), Mathf.Clamp(angle / 60f, -1f, 1f));
        }

        private Vector3[] PathTo(Vector3 target, out Vector3 goal)
        {
            var path = new NavMeshPath();
            NavMesh.SamplePosition(target, out var hit, 4f, NavMesh.AllAreas);
            goal = hit.hit ? hit.position : target;
            NavMesh.CalculatePath(_player.transform.position, goal, NavMesh.AllAreas, path);
            return path.status == NavMeshPathStatus.PathInvalid ? new[] { goal } : path.corners.Skip(1).ToArray();
        }

        private IEnumerator WalkTo(Vector3 target, float stopDistance, float timeout, Func<bool> until = null)
        {
            var corners = PathTo(target, out var goal);
            var i = 0;
            var frames = Mathf.RoundToInt(timeout * VideoFps);
            for (var f = 0; f < frames && Flat(goal - _player.transform.position) > stopDistance; f++)
            {
                if (until != null && until()) break;
                while (i < corners.Length - 1 && Flat(corners[i] - _player.transform.position) < 0.8f) i++;
                var to = corners[Mathf.Min(i, corners.Length - 1)] - _player.transform.position;
                var ahead = corners[Mathf.Min(i + 1, corners.Length - 1)];
                Steer(to, 1f, Vector3.Lerp(_player.transform.position + to, ahead, 0.5f));
                yield return Frame();
            }

            _padState = new GamepadState();
            yield return Frame();
        }

        private EnemyController Nearest(float maxDistance = 60f) => Object.FindObjectsByType<EnemyController>()
            .Where(e => e != null && e.isActiveAndEnabled && e.Health != null && e.Health.IsAlive && Flat(e.Position - _player.transform.position) < maxDistance)
            .OrderBy(e => Flat(e.Position - _player.transform.position)).FirstOrDefault();

        private static float BodyRadius(EnemyController enemy)
        {
            var agent = enemy.GetComponent<NavMeshAgent>();
            return agent != null ? agent.radius * Mathf.Abs(enemy.transform.lossyScale.x) : 0.35f;
        }

        private enum FightInput
        {
            Keys,
            Touch,
        }

        /// <summary>
        /// Fights the nearest enemies for up to <paramref name="seconds"/> or <paramref name="kills"/> kills: slot 2 from range
        /// when it is a ready Fireball, slot 1 when in weapon reach (a staff reaches far: its bolts fly), Heal on slot 2 below
        /// half HP. <paramref name="input"/>: keys 1 / 2 and the pad stick, or the phone's thumb buttons and joystick.
        /// <paramref name="moves"/>: a jump and a roll now and then while closing in.
        /// </summary>
        private IEnumerator Fight(float seconds, int kills, FightInput input, string targetStill = null, bool moves = false, float maxDistance = 60f,
            Func<bool> until = null)
        {
            var hud = Field<HudScreen>(_ui, "hud");
            var nextPotion = 0;
            var killed = 0;
            EnemyController current = null;
            var frames = Mathf.RoundToInt(seconds * VideoFps);
            var nextMove = 45;
            var moveToggle = false;
            for (var f = 0; f < frames && killed < kills; f++)
            {
                if (_ui.State != UIState.Hud || (until != null && until())) break;
                if (current != null && !current.Health.IsAlive)
                {
                    killed++;
                    current = null;
                    if (killed >= kills) break;
                }

                if (current == null) current = Nearest(maxDistance);
                if (current == null)
                {
                    yield return Idle(input);
                    continue;
                }

                var to = current.Position - _player.transform.position;
                var dist = Flat(to) - Mathf.Max(0f, BodyRadius(current) - 0.35f);
                var weapon = _inv.EquippedWeaponId;
                var ranged = weapon == CombatIds.Staff || weapon == WorldIds.RuneStaff;
                var reach = ranged ? 8.5f : 1.9f;
                var slot = -1;
                var s2 = _slots.GetState(1);
                var facing = Vector3.Angle(_player.transform.forward, new Vector3(to.x, 0f, to.z));
                var aimed = Mathf.Abs(Vector3.SignedAngle(_cam.GetComponent<ThirdPersonCamera>().PlanarForward, new Vector3(to.x, 0f, to.z), Vector3.up)) < 12f;
                var v = _player.Vitals;
                if (s2.Id == CombatIds.Heal && s2.Ready && s2.EnoughMana && v.Health < v.MaxHealth * 0.55f) slot = 1;
                else if (s2.Id == CombatIds.Fireball && s2.Ready && s2.EnoughMana && dist > 3.5f && dist < 11f && aimed && facing < 20f) slot = 1;
                else if (dist < reach && facing < (ranged ? 15f : 40f) && _slots.GetState(0).Ready) slot = 0;
                var close = ranged ? dist > 7.5f : dist > 1.6f;
                var speed = close ? (dist > 4f ? 1f : 0.6f) : (facing > 15f ? 0.12f : 0f);
                var move = close || facing > 15f ? to : Vector3.zero;

                // a jump or a roll towards the enemy while closing in (shows the moves, as a player would)
                var extra = -1;
                if (moves && close && dist > 4f && f >= nextMove && _motor.IsGrounded)
                {
                    extra = moveToggle ? 1 : 0;
                    moveToggle = !moveToggle;
                    nextMove = f + 75;
                }

                if (input == FightInput.Keys)
                {
                    Steer(move, speed, current.Position);
                    if (extra == 0) _padState = _padState.WithButton(GamepadButton.South);
                    if (extra == 1) _padState = _padState.WithButton(GamepadButton.East);
                    // a health potion (D-pad up) when a crowd has worn the hero down, as a player would
                    if (v.Health < v.MaxHealth * 0.35f && f >= nextPotion && _inv.GetCount(HealthPotion) > 0)
                    {
                        _padState = _padState.WithButton(GamepadButton.DpadUp);
                        nextPotion = f + 60;
                    }

                    if (slot >= 0 && !_caster.IsCasting)
                    {
                        if (slot == 1 && s2.Id == _castSpell) _castFrame = Time.frameCount;
                        InputSystem.QueueStateEvent(_kb, new KeyboardState(slot == 0 ? Key.Digit1 : Key.Digit2));
                        yield return Frame();
                        InputSystem.QueueStateEvent(_kb, new KeyboardState());
                    }

                    yield return Frame();
                    if (_castStill != null && _castFrame >= 0 && Time.frameCount - _castFrame >= 5)
                    {
                        Still(_castStill);
                        _castStill = null;
                    }
                }
                else
                {
                    TouchSteer(move, speed, current.Position);
                    if (extra >= 0) yield return TapButton(extra == 0 ? "JumpButton" : "DodgeButton", 3);
                    if (slot >= 0 && !_caster.IsCasting) yield return TapButton(slot == 0 ? "AttackSlotButton" : "MagicSlotButton", 4);
                    else yield return Frame();
                }

                var shown = hud.TargetFrame != null ? hud.TargetFrame.Target : null;
                if (targetStill != null && shown != null && shown.Health < shown.MaxHealth * 0.8f)
                {
                    Still(targetStill);
                    targetStill = null;
                }
            }

            if (input == FightInput.Touch) yield return StickRelease();
            _padState = new GamepadState();
            yield return Frame();
        }

        private IEnumerator Idle(FightInput input)
        {
            if (input == FightInput.Touch) TouchSteer(Vector3.zero, 0f, _player.transform.position + _player.transform.forward);
            else _padState = new GamepadState();
            yield return Frame();
        }

        /// <summary>Screen position (game camera pixels = video pixels) of a UI element while the canvases sit in front of the camera.</summary>
        private Vector2 ScreenPoint(Transform t)
        {
            var rt = t as RectTransform;
            var world = rt != null ? rt.TransformPoint(rt.rect.center) : t.position;
            return RectTransformUtility.WorldToScreenPoint(_cam, world);
        }

        // ------------------------------------------------------------------ fingers (phone layout)

        private GameObject _mobileRoot;
        private FloatingJoystick _stick;
        private TouchLookArea _lookArea;
        private const int StickFinger = 1, ButtonFinger = 2, LookFinger = 3;
        private Vector2 _stickStart;
        private bool _stickDown;
        private readonly Dictionary<int, (GameObject target, PointerEventData data)> _fingers = new Dictionary<int, (GameObject, PointerEventData)>();

        /// <summary>
        /// Phone layout: a virtual Touchscreen (so the game is in its touch mode), the mobile controls always shown and the
        /// HUD's touch layout. The video size becomes <paramref name="w"/> x <paramref name="h"/> (e.g. 2400 x 1080).
        /// </summary>
        private IEnumerator EnterPhoneLayout(int w, int h)
        {
            if (_touch == null) _touch = InputSystem.AddDevice<Touchscreen>("VideoTouch");
            UILayoutMode.ForceTouch = true;
            _mobile.SetMode(MobileControlsVisibility.Mode.AlwaysShow);
            SetVideoSize(w, h);
            yield return Frames(3);
            _ui.RefreshVisible();
            _stick = Object.FindObjectsByType<FloatingJoystick>().FirstOrDefault();
            _lookArea = Object.FindObjectsByType<TouchLookArea>().FirstOrDefault();
            Assert.IsNotNull(_stick, "the mobile joystick is shown");
            _mobileRoot = _stick.GetComponentInParent<MobileControlsHub>(true) != null
                ? _stick.GetComponentInParent<MobileControlsHub>(true).gameObject
                : _stick.transform.root.gameObject;
            yield return Frames(5);

            // Probe: does a touch on the virtual touchscreen reach the joystick through the EventSystem?
            var p = StickRest();
            QueueTouch(StickFinger, p, TouchPhase.Began);
            yield return Frame();
            yield return Frame();
            _realTouch = _stick.IsHeld;
            QueueTouch(StickFinger, p, TouchPhase.Ended);
            yield return Frame();
            if (!_stick.IsHeld) yield return Frame();
            Log(_realTouch
                ? "VIDEO fingers: touchscreen events through the EventSystem"
                : "VIDEO fingers: touchscreen events did not reach the controls in batch mode; pointer events sent to the controls instead");
        }

        private Vector2 StickRest()
        {
            var zone = (RectTransform)_stick.transform;
            var r = zone.rect;
            return RectTransformUtility.WorldToScreenPoint(_cam, zone.TransformPoint(new Vector2(r.xMin + r.width * 0.35f, r.yMin + r.height * 0.35f)));
        }

        private void QueueTouch(int id, Vector2 position, TouchPhase phase)
        {
            InputSystem.QueueStateEvent(_touch, new TouchState { touchId = id, phase = phase, position = position, pressure = 1f });
        }

        /// <summary>Finger <paramref name="id"/> down on <paramref name="target"/> (a touch, or a pointer event on the control).</summary>
        private void FingerDown(int id, GameObject target, Vector2 position)
        {
            if (_realTouch)
            {
                QueueTouch(id, position, TouchPhase.Began);
                return;
            }

            var e = new PointerEventData(EventSystem.current) { pointerId = id, position = position, pressPosition = position, button = PointerEventData.InputButton.Left };
            ExecuteEvents.Execute(target, e, ExecuteEvents.pointerDownHandler);
            _fingers[id] = (target, e);
        }

        private void FingerMove(int id, Vector2 position)
        {
            if (_realTouch)
            {
                QueueTouch(id, position, TouchPhase.Moved);
                return;
            }

            if (!_fingers.TryGetValue(id, out var f)) return;
            f.data.delta = position - f.data.position;
            f.data.position = position;
            f.data.dragging = true;
            ExecuteEvents.Execute(f.target, f.data, ExecuteEvents.dragHandler);
        }

        private void FingerUp(int id, Vector2 position)
        {
            if (_realTouch)
            {
                QueueTouch(id, position, TouchPhase.Ended);
                return;
            }

            if (!_fingers.TryGetValue(id, out var f)) return;
            f.data.position = position;
            ExecuteEvents.Execute(f.target, f.data, ExecuteEvents.pointerUpHandler);
            _fingers.Remove(id);
        }

        /// <summary>Thumb on the joystick towards <paramref name="direction"/>; a second finger turns the camera when needed.</summary>
        private void TouchSteer(Vector3 direction, float speed, Vector3 lookAt)
        {
            var (stick, turn) = SteerValues(direction, speed, lookAt);
            if (!_stickDown)
            {
                if (stick.sqrMagnitude < 0.0001f) return;
                _stickStart = StickRest();
                FingerDown(StickFinger, _stick.gameObject, _stickStart);
                _stickDown = true;
                return;
            }

            var range = _stick.MovementRange * _stick.Scale * 1.15f;
            FingerMove(StickFinger, _stickStart + stick * range);
            if (_lookArea != null && Mathf.Abs(turn) > 0.12f) LookDrag(turn);
            else LookRelease();
        }

        private bool _lookDown;
        private Vector2 _lookPos;

        private void LookDrag(float turn)
        {
            var area = (RectTransform)_lookArea.transform;
            if (!_lookDown)
            {
                var r = area.rect;
                _lookPos = RectTransformUtility.WorldToScreenPoint(_cam, area.TransformPoint(new Vector2(r.center.x, r.yMin + r.height * 0.55f)));
                FingerDown(LookFinger, _lookArea.gameObject, _lookPos);
                _lookDown = true;
                return;
            }

            _lookPos += new Vector2(turn * 9f, 0f);
            FingerMove(LookFinger, _lookPos);
        }

        private void LookRelease()
        {
            if (!_lookDown) return;
            FingerUp(LookFinger, _lookPos);
            _lookDown = false;
        }

        private IEnumerator StickRelease()
        {
            LookRelease();
            if (_stickDown)
            {
                FingerUp(StickFinger, _stickStart);
                _stickDown = false;
            }

            yield return Frame();
        }

        private MobileActionButton ThumbButton(string name) =>
            _mobileRoot.GetComponentsInChildren<MobileActionButton>(true).First(b => b.name == name);

        /// <summary>Taps a thumb button of the mobile controls (held for <paramref name="frames"/> frames).</summary>
        private IEnumerator TapButton(string name, int frames)
        {
            var button = ThumbButton(name);
            var p = ScreenPoint(button.transform);
            FingerDown(ButtonFinger, button.gameObject, p);
            for (var i = 0; i < frames; i++) yield return Frame();
            FingerUp(ButtonFinger, p);
            yield return Frame();
        }

        /// <summary>Walks with the joystick along the navmesh path (the camera turned by a second finger).</summary>
        private IEnumerator TouchWalkTo(Vector3 target, float stopDistance, float timeout, Func<bool> until = null)
        {
            var corners = PathTo(target, out var goal);
            var i = 0;
            var frames = Mathf.RoundToInt(timeout * VideoFps);
            for (var f = 0; f < frames && Flat(goal - _player.transform.position) > stopDistance && (until == null || !until()); f++)
            {
                while (i < corners.Length - 1 && Flat(corners[i] - _player.transform.position) < 0.8f) i++;
                var to = corners[Mathf.Min(i, corners.Length - 1)] - _player.transform.position;
                var ahead = corners[Mathf.Min(i + 1, corners.Length - 1)];
                TouchSteer(to, 1f, Vector3.Lerp(_player.transform.position + to, ahead, 0.5f));
                yield return Frame();
            }

            yield return StickRelease();
        }

        // ------------------------------------------------------------------ recording

        private const string ComposeShaderPath = "Assets/_Project/Game/Tests/PlayMode/VideoCompose.shader";
        private RenderTexture _rtOut;
        private Material _composeMat;
        private readonly List<Task> _writes = new List<Task>();
        private int _recordMask;
        private bool _recordPost;
        private AntialiasingMode _recordAa;
        private double _realSeconds;
        private int _targetFrameRate, _vSync;

        /// <summary>
        /// Starts writing frames. While recording, the camera's own per-frame render is made cheap (nothing culled, no post)
        /// and every frame is rendered once by <see cref="Compose"/>: the GPU composites world and UI, the frame is read
        /// back asynchronously and encoded on a worker thread, so a frame costs about one game frame of real time
        /// (UI animations run on unscaled = real time; see the report of the average real frame time at the end).
        /// </summary>
        private void StartRecording(int w = 1920, int h = 1080)
        {
            _uiLayer = LayerMask.NameToLayer("UI");
            SetVideoSize(w, h);
            var data = _cam.GetComponent<UniversalAdditionalCameraData>();
            _recordMask = _cam.cullingMask;
            _recordPost = data != null && data.renderPostProcessing;
            _recordAa = data != null ? data.antialiasing : AntialiasingMode.None;
            if (_composeMat == null) _composeMat = new Material(AssetDatabase.LoadAssetAtPath<Shader>(ComposeShaderPath));
            if (_hook == null)
            {
                _hook = new GameObject("VideoHook").AddComponent<VideoHook>();
                _hook.OnLate = OnVideoFrame;
            }

            _targetFrameRate = Application.targetFrameRate;
            _vSync = QualitySettings.vSyncCount;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = VideoFps; // a frame never runs faster than real 30 fps
            _realSeconds = 0;
            _recording = true;
            CameraIdle();
        }

        /// <summary>Runs <paramref name="wait"/> without writing frames (a cut in the video), e.g. while enemies respawn.</summary>
        private IEnumerator OffCamera(IEnumerator wait)
        {
            _videoPaused = true;
            try
            {
                yield return wait;
            }
            finally
            {
                _videoPaused = false;
            }
        }

        /// <summary>Stops recording and waits for the frames still being read back and written.</summary>
        private void StopRecording()
        {
            if (!_recording && _writes.Count == 0) return;
            if (_recording)
            {
                Application.targetFrameRate = _targetFrameRate;
                QualitySettings.vSyncCount = _vSync;
                CameraGame();
            }

            _recording = false;
            AsyncGPUReadback.WaitAllRequests();
            Task.WaitAll(_writes.ToArray());
            _writes.Clear();
            if (_videoFrames > 0)
                Log($"VIDEO real time per recorded frame: {_realSeconds / _videoFrames * 1000.0:F1} ms (game time {1000.0 / VideoFps:F1} ms)");
        }

        /// <summary>Camera's own per-frame render while recording: nothing culled and no post (the video frame is rendered by Compose).</summary>
        private void CameraIdle()
        {
            _cam.cullingMask = 0;
            var data = _cam.GetComponent<UniversalAdditionalCameraData>();
            if (data != null) data.renderPostProcessing = false;
        }

        private void CameraGame()
        {
            _cam.cullingMask = _recordMask;
            var data = _cam.GetComponent<UniversalAdditionalCameraData>();
            if (data == null) return;
            data.renderPostProcessing = _recordPost;
            data.antialiasing = _recordAa;
        }

        private void SetVideoSize(int w, int h)
        {
            if (_rtScreen != null && _rw == w && _rh == h) return;
            DestroyTargets();
            _rw = w;
            _rh = h;
            _rtScreen = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "VideoScreen" };
            _rtWorld = Rt(w, h, 2);
            _rtBlack = Rt(w, h, 1);
            _rtWhite = Rt(w, h, 1);
            _rtOut = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "VideoOut" };
            _tOut = new Texture2D(w, h, TextureFormat.RGBA32, false);
            // The camera renders into a video-sized target: camera pixels = video pixels for every screen-space computation.
            _cam.targetTexture = _rtScreen;
            _cam.aspect = w / (float)h;
        }

        private static RenderTexture Rt(int w, int h, int aa) =>
            new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = aa };

        private void DestroyTargets()
        {
            AsyncGPUReadback.WaitAllRequests();
            if (_cam != null && _cam.targetTexture == _rtScreen) _cam.targetTexture = null;
            foreach (var o in new Object[] { _rtScreen, _rtWorld, _rtBlack, _rtWhite, _rtOut, _tOut })
            {
                if (o != null) Object.Destroy(o);
            }

            _rtScreen = _rtWorld = _rtBlack = _rtWhite = _rtOut = null;
            _tOut = null;
        }

        /// <summary>Saves the current state as a PNG still (composited now, like a video frame).</summary>
        private void Still(string name)
        {
            if (!_recording || _cam == null) return;
            Compose();
            var prev = RenderTexture.active;
            RenderTexture.active = _rtOut;
            _tOut.ReadPixels(new Rect(0, 0, _rw, _rh), 0, 0, false);
            RenderTexture.active = prev;
            File.WriteAllBytes(Path.Combine(_videoDir, name + ".png"), _tOut.EncodeToPNG());
            Log("VIDEO still " + name);
        }

        private void OnVideoFrame()
        {
            if (!_recording || _videoPaused || Time.captureFramerate == 0 || _cam == null) return;
            if (_cam.targetTexture != _rtScreen) _cam.targetTexture = _rtScreen; // e.g. after the menu camp gave the camera back
            if (_videoFrames > 0) _realSeconds += Time.unscaledDeltaTime;
            Compose();
            var path = Path.Combine(_videoDir, $"f{_videoFrames:D5}.jpg");
            var w = (uint)_rw;
            var h = (uint)_rh;
            _videoFrames++;
            AsyncGPUReadback.Request(_rtOut, 0, TextureFormat.RGBA32, request =>
            {
                if (request.hasError)
                {
                    Debug.LogError("VIDEO readback failed for " + path);
                    return;
                }

                var bytes = request.GetData<byte>().ToArray();
                _writes.Add(Task.Run(() => File.WriteAllBytes(path, ImageConversion.EncodeArrayToJPG(bytes, GraphicsFormat.R8G8B8A8_UNorm, w, h, 0, 92))));
            });
        }

        /// <summary>Every screen-space root canvas (also those made later, e.g. the damage numbers) goes on the UI layer.</summary>
        private List<Canvas> UiCanvases()
        {
            var list = new List<Canvas>();
            foreach (var c in Object.FindObjectsByType<Canvas>())
            {
                if (!c.isRootCanvas || !c.isActiveAndEnabled) continue;
                var ours = _placed.Any(p => p.Item1 == c);
                if (!ours)
                {
                    if (c.renderMode == RenderMode.WorldSpace) continue;
                    _placed.Add((c, new CanvasState(c)));
                    foreach (var t in c.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = _uiLayer;
                }

                list.Add(c);
            }

            return list.OrderBy(c => c.sortingOrder).ToList();
        }

        /// <summary>
        /// World (game camera with its post) + UI (same camera, UI layer only, no post) over black and over white; the GPU
        /// composites them into <see cref="_rtOut"/>: result = over-black + world * (over-white - over-black).
        /// </summary>
        private void Compose()
        {
            var data = _cam.GetComponent<UniversalAdditionalCameraData>();
            var flags = _cam.clearFlags;
            var bg = _cam.backgroundColor;
            try
            {
                _cam.aspect = _rw / (float)_rh;
                CameraGame();
                _cam.cullingMask = _recordMask & ~(1 << _uiLayer);
                Render(_rtWorld);

                var canvases = UiCanvases();
                for (var i = 0; i < canvases.Count; i++) PlaceForVideo(canvases[i], 0.3f - 0.012f * i);
                Canvas.ForceUpdateCanvases();
                _cam.cullingMask = 1 << _uiLayer;
                _cam.clearFlags = CameraClearFlags.SolidColor;
                if (data != null)
                {
                    data.renderPostProcessing = false;
                    data.antialiasing = AntialiasingMode.None;
                }

                _cam.backgroundColor = Color.black;
                Render(_rtBlack);
                _cam.backgroundColor = Color.white;
                Render(_rtWhite);
            }
            finally
            {
                _cam.clearFlags = flags;
                _cam.backgroundColor = bg;
                CameraIdle();
                _cam.targetTexture = _rtScreen;
            }

            _composeMat.SetTexture("_Black", _rtBlack);
            _composeMat.SetTexture("_White", _rtWhite);
            Graphics.Blit(_rtWorld, _rtOut, _composeMat);
        }

        /// <summary>The canvas in world space in front of the camera, sized to the video (canvas units = video pixels).</summary>
        private void PlaceForVideo(Canvas canvas, float distance)
        {
            var scaler = canvas.GetComponent<CanvasScaler>();
            if (scaler != null) scaler.enabled = false;
            if (canvas.renderMode != RenderMode.WorldSpace) canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = _cam;
            canvas.scaleFactor = 1f;
            var rect = (RectTransform)canvas.transform;
            rect.pivot = new Vector2(0.5f, 0.5f);
            var size = new Vector2(_rw * 1080f / _rh, 1080f);
            if (rect.sizeDelta != size) rect.sizeDelta = size;
            var height = 2f * distance * Mathf.Tan(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            rect.localScale = Vector3.one * (height / 1080f);
            rect.SetPositionAndRotation(_cam.transform.position + _cam.transform.forward * distance, _cam.transform.rotation);
        }

        private void Render(RenderTexture rt)
        {
            _cam.targetTexture = rt;
            _cam.Render();
        }

        [DefaultExecutionOrder(32000)]
        private sealed class VideoHook : MonoBehaviour
        {
            public Action OnLate;
            private void LateUpdate() => OnLate?.Invoke();
        }
    }
}
#endif

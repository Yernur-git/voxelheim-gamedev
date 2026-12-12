#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace Voxelheim.Player.PlayModeTests
{
    /// <summary>
    /// A6: Player/Interact is a plain press (no Hold). The mobile Interact button is an on-screen button on
    /// &lt;Gamepad&gt;/buttonNorth, so a virtual gamepad's North button stands in for one tap: a short tap fires exactly one
    /// interaction, and keeping the button down does not fire more.
    /// </summary>
    public class InteractTapPlayTests
    {
        private const string AssetPath = "Assets/_Project/Input/VoxelheimControls.inputactions";

        [UnityTest]
        public IEnumerator One_tap_on_the_interact_button_is_one_interaction()
        {
            var source = AssetDatabase.LoadAssetAtPath<InputActionAsset>(AssetPath);
            Assert.IsNotNull(source);
            var asset = Object.Instantiate(source); // a private copy: the project-wide actions stay untouched

            // A batch-mode editor has no focused game view: process events manually and ignore focus for this test, so
            // the queued gamepad events reach the action. The three values are put back in the finally block.
            var settings = InputSystem.settings;
            var updateMode = settings.updateMode;
            var background = settings.backgroundBehavior;
            var editorBehaviour = settings.editorInputBehaviorInPlayMode;
            settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            var pad = InputSystem.AddDevice<Gamepad>("InteractTapTestPad");
            try
            {
                var interact = asset.FindAction("Player/Interact");
                var performed = 0;
                interact.performed += _ => performed++;
                interact.Enable();

                // Tap: press and release within one frame each.
                InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.North));
                InputSystem.Update();
                Assert.AreEqual(1, performed, "the press itself performs Interact (a Hold would wait 0.4 s)");
                InputSystem.QueueStateEvent(pad, new GamepadState());
                InputSystem.Update();
                Assert.AreEqual(1, performed, "the release does not perform again");

                // Long press: still one interaction.
                InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.North));
                InputSystem.Update();
                yield return new WaitForSecondsRealtime(0.6f);
                InputSystem.Update();
                Assert.AreEqual(2, performed, "one interaction per press, none while held");
                InputSystem.QueueStateEvent(pad, new GamepadState());
                InputSystem.Update();
                Assert.AreEqual(2, performed);
                interact.Disable();
            }
            finally
            {
                InputSystem.RemoveDevice(pad);
                settings.updateMode = updateMode;
                settings.backgroundBehavior = background;
                settings.editorInputBehaviorInPlayMode = editorBehaviour;
                Object.Destroy(asset);
            }
        }
    }
}
#endif

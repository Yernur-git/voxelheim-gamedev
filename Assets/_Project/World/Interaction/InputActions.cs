using UnityEngine.InputSystem;

namespace Voxelheim.World
{
    /// <summary>
    /// Finds project-wide actions by name (e.g. "Player/Interact"). If the project-wide asset or the action is
    /// missing, a private fallback action with a keyboard/gamepad binding is created so test scenes still work.
    /// </summary>
    public static class InputActions
    {
        public static InputAction Find(string path, params string[] fallbackBindings)
        {
            var action = InputSystem.actions != null ? InputSystem.actions.FindAction(path) : null;
            if (action == null)
            {
                action = new InputAction(path, InputActionType.Button);
                foreach (var b in fallbackBindings) action.AddBinding(b);
                UnityEngine.Debug.LogWarning($"World: input action '{path}' not found, using a fallback binding.");
            }

            if (!action.enabled) action.Enable();
            return action;
        }

        public static InputAction Interact() => Find("Player/Interact", "<Keyboard>/e", "<Gamepad>/buttonNorth");

        /// <summary>"E" for keyboard players; used in prompts.</summary>
        public static string KeyName(InputAction action, string fallback)
        {
            if (action == null) return fallback;
            var s = action.GetBindingDisplayString(InputBinding.MaskByGroup("Keyboard&Mouse"));
            return string.IsNullOrEmpty(s) ? fallback : s;
        }
    }
}

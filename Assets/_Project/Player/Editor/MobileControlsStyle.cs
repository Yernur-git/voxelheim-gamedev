using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem.OnScreen;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Voxelheim.Player.EditorTools
{
    /// <summary>
    /// Final-polish layout of the on-screen controls (Android first), applied IN PLACE to MobileControls.prefab so the
    /// objects the game scene wires (root components, Controls, LookArea, InteractButton) keep their identities:
    /// <list type="bullet">
    /// <item>Controls get a CanvasGroup (faded out and non-interactive under menus by <see cref="MobileControlsVisibility"/>)
    /// and a SafeArea child (<see cref="MobileSafeArea"/>) that holds everything a thumb presses.</item>
    /// <item>Left: an invisible MoveZone (left 42 % of the safe area, below the top HUD band) with a
    /// <see cref="FloatingJoystick"/>: the pixel ring appears under the thumb.</item>
    /// <item>Right: a cluster anchored to the safe area's bottom-right corner (scaled by ControlSettings.ButtonScale):
    /// Attack (biggest, combat slot 1, hold to keep swinging), Roll and Jump side by side left of it, Magic (slot 2)
    /// above it, Interact above Jump (only while something is in reach).</item>
    /// <item>No permanent text labels: original pixel icons (<see cref="MobileControlsArt"/>). The Interact button keeps
    /// its small localized caption because it only appears in context.</item>
    /// </list>
    /// The old OnScreenStick / OnScreenButton objects are replaced; bindings are unchanged (virtual gamepad:
    /// leftStick, buttonWest = slot 1, rightShoulder = slot 2, buttonSouth = jump, buttonEast = dodge, buttonNorth = use).
    /// Batch: -executeMethod Voxelheim.Player.EditorTools.MobileControlsStyle.ApplyToPrefab
    /// </summary>
    public static class MobileControlsStyle
    {
        public const string SafeAreaName = "SafeArea";
        public const string MoveZoneName = "MoveZone";
        public const string RightClusterName = "RightCluster";
        public const string AttackName = "AttackSlotButton";
        public const string MagicName = "MagicSlotButton";

        /// <summary>Button layout in the right cluster (reference 1920 x 1080 units from the safe-area bottom-right).</summary>
        public static readonly (string Name, string Path, Vector2 Pos, float Size, int Slot, string Icon, bool Primary)[] Buttons =
        {
            (AttackName, "<Gamepad>/buttonWest", new Vector2(-170f, 165f), 176f, 0, "mc_icon_sword", true),
            ("DodgeButton", "<Gamepad>/buttonEast", new Vector2(-366f, 92f), 112f, -1, "mc_icon_roll", false),
            ("JumpButton", "<Gamepad>/buttonSouth", new Vector2(-350f, 256f), 112f, -1, "mc_icon_jump", false),
            (MagicName, "<Gamepad>/rightShoulder", new Vector2(-184f, 356f), 128f, 1, "mc_icon_fireball", false),
            (PlayerIntegrationSetup.InteractButtonName, "<Gamepad>/buttonNorth", new Vector2(-392f, 440f), 108f, -1, "mc_icon_interact", false),
        };

        public static readonly Vector2 StickRest = new Vector2(250f, 230f);
        public const float StickSize = 196f; // HUD v2 budget: touch HUD + controls cover <= 15 % of the screen
        public const float KnobSize = 90f;
        public const float StickRange = 76f;
        public const float AttackRepeat = 0.12f;

        [MenuItem("Voxelheim/Player/Final polish/Rebuild mobile controls")]
        public static void ApplyToPrefab()
        {
            MobileControlsArt.Build();
            var root = PrefabUtility.LoadPrefabContents(PlayerContentBuilder.MobilePrefabPath);
            try
            {
                Apply(root);
                PrefabUtility.SaveAsPrefabAsset(root, PlayerContentBuilder.MobilePrefabPath, out var saved);
                if (!saved) throw new InvalidOperationException("Could not save " + PlayerContentBuilder.MobilePrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[Player] MOBILE_CONTROLS rebuilt " + PlayerContentBuilder.MobilePrefabPath);
        }

        public static void Apply(GameObject root)
        {
            if (AssetDatabase.LoadAssetAtPath<Sprite>(MobileControlsArt.PathOf("mc_button")) == null) MobileControlsArt.Build();

            var controls = Require(root, "Controls");
            var group = controls.GetComponent<CanvasGroup>();
            if (group == null) group = controls.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 1f;
            group.blocksRaycasts = true;
            group.interactable = true;

            // camera drag: everything right of the move zone, below the top HUD band (buttons sit above it and win)
            var look = Require(root, "LookArea");
            look.SetParent(controls, false);
            look.SetSiblingIndex(0);
            Stretch(look, new Vector2(0.42f, 0f), new Vector2(1f, 0.8f));

            var safe = Child(controls, SafeAreaName);
            Stretch(safe, Vector2.zero, Vector2.one);
            if (safe.GetComponent<MobileSafeArea>() == null) safe.gameObject.AddComponent<MobileSafeArea>();
            safe.SetSiblingIndex(1);

            // old controls replaced by the floating stick
            var oldStick = PlayerContentBuilder.FindDeep(root.transform, "MoveStick");
            if (oldStick != null) Object.DestroyImmediate(oldStick.gameObject);

            var joystick = BuildStick(safe);

            var cluster = Child(safe, RightClusterName);
            cluster.anchorMin = cluster.anchorMax = new Vector2(1f, 0f);
            cluster.pivot = new Vector2(1f, 0f);
            cluster.anchoredPosition = Vector2.zero;
            cluster.sizeDelta = new Vector2(520f, 520f);
            cluster.localScale = Vector3.one;

            var slotButtons = new MobileActionButton[2];
            foreach (var spec in Buttons)
            {
                var button = BuildButton(root, cluster, spec);
                if (spec.Slot >= 0) slotButtons[spec.Slot] = button;
            }

            var hub = root.GetComponent<MobileControlsHub>();
            if (hub == null) hub = root.AddComponent<MobileControlsHub>();
            hub.Configure(joystick, slotButtons, new[] { cluster }, new MobileControlsHub.Icons
            {
                sword = MobileControlsArt.Load("mc_icon_sword"),
                axe = MobileControlsArt.Load("mc_icon_axe"),
                staff = MobileControlsArt.Load("mc_icon_staff"),
                fireball = MobileControlsArt.Load("mc_icon_fireball"),
                heal = MobileControlsArt.Load("mc_icon_heal"),
                spell = MobileControlsArt.Load("mc_icon_fireball"),
                empty = MobileControlsArt.Load("mc_icon_empty"),
            });
            EditorUtility.SetDirty(hub);

            PlayerIntegrationSetup.ConfigureMobileControls(root); // Interact caption key + InteractButtonVisibility
        }

        private static FloatingJoystick BuildStick(RectTransform safe)
        {
            var zone = Child(safe, MoveZoneName);
            zone.anchorMin = Vector2.zero;
            zone.anchorMax = new Vector2(0.42f, 0.78f);
            zone.pivot = Vector2.zero;
            zone.offsetMin = zone.offsetMax = Vector2.zero;
            var hit = Component<Image>(zone.gameObject);
            hit.sprite = null;
            hit.color = new Color(1f, 1f, 1f, 0f); // invisible, but takes the touch
            hit.raycastTarget = true;

            var stickBase = Child(zone, "StickBase");
            stickBase.anchorMin = stickBase.anchorMax = Vector2.zero;
            stickBase.pivot = new Vector2(0.5f, 0.5f);
            stickBase.anchoredPosition = StickRest;
            stickBase.sizeDelta = new Vector2(StickSize, StickSize);
            Component<CanvasGroup>(stickBase.gameObject).blocksRaycasts = false;
            var ring = Component<Image>(stickBase.gameObject);
            ring.sprite = MobileControlsArt.Load("mc_stick_ring");
            ring.color = Color.white;
            ring.raycastTarget = false;

            var knob = Child(stickBase, "Knob");
            knob.anchorMin = knob.anchorMax = new Vector2(0.5f, 0.5f);
            knob.pivot = new Vector2(0.5f, 0.5f);
            knob.anchoredPosition = Vector2.zero;
            knob.sizeDelta = new Vector2(KnobSize, KnobSize);
            var knobImage = Component<Image>(knob.gameObject);
            knobImage.sprite = MobileControlsArt.Load("mc_stick_knob");
            knobImage.color = Color.white;
            knobImage.raycastTarget = false;

            var stick = Component<FloatingJoystick>(zone.gameObject);
            stick.controlPath = "<Gamepad>/leftStick";
            stick.Configure(stickBase, knob, StickRange);
            EditorUtility.SetDirty(stick);
            return stick;
        }

        private static MobileActionButton BuildButton(GameObject root, RectTransform cluster,
            (string Name, string Path, Vector2 Pos, float Size, int Slot, string Icon, bool Primary) spec)
        {
            var existing = PlayerContentBuilder.FindDeep(root.transform, spec.Name) as RectTransform;
            var rt = existing != null ? existing : new GameObject(spec.Name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(cluster, false);
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = spec.Pos;
            rt.sizeDelta = new Vector2(spec.Size, spec.Size) * 1.12f; // touch target a little larger than the art
            rt.localScale = Vector3.one;

            foreach (var stale in rt.GetComponents<OnScreenButton>()) Object.DestroyImmediate(stale);
            var hit = Component<Image>(rt.gameObject);
            hit.sprite = MobileControlsArt.Load("mc_button_disc");
            hit.color = new Color(1f, 1f, 1f, 0f);
            hit.raycastTarget = true;

            // the old label is kept only on Interact (contextual caption); every other text goes
            var label = rt.Find("Label");
            if (label != null && spec.Name != PlayerIntegrationSetup.InteractButtonName)
            {
                Object.DestroyImmediate(label.gameObject);
                label = null;
            }

            var face = Child(rt, "Face");
            Center(face, Vector2.zero, spec.Size);
            var faceImage = Component<Image>(face.gameObject);
            faceImage.sprite = MobileControlsArt.Load(spec.Primary ? "mc_button_primary" : "mc_button");
            faceImage.color = Color.white;
            faceImage.raycastTarget = false;
            face.SetSiblingIndex(0);

            Image cooldown = null;
            if (spec.Slot >= 0)
            {
                var cd = Child(face, "Cooldown");
                Center(cd, Vector2.zero, spec.Size * 0.9f);
                cooldown = Component<Image>(cd.gameObject);
                cooldown.sprite = MobileControlsArt.Load("mc_button_disc");
                cooldown.color = new Color(0.05f, 0.035f, 0.02f, 0.62f);
                cooldown.type = Image.Type.Filled;
                cooldown.fillMethod = Image.FillMethod.Radial360;
                cooldown.fillOrigin = (int)Image.Origin360.Top;
                cooldown.fillClockwise = false;
                cooldown.fillAmount = 0f;
                cooldown.enabled = false;
                cooldown.raycastTarget = false;
            }

            var icon = Child(face, "Icon");
            var iconSize = Mathf.Round(spec.Size * (spec.Primary ? 0.5f : 0.56f) / MobileControlsArt.IconSize) * MobileControlsArt.IconSize;
            Center(icon, Vector2.zero, Mathf.Max(MobileControlsArt.IconSize * 3f, iconSize));
            var iconImage = Component<Image>(icon.gameObject);
            iconImage.sprite = MobileControlsArt.Load(spec.Icon);
            iconImage.color = Color.white;
            iconImage.raycastTarget = false;
            icon.SetAsLastSibling();

            var rim = Child(face, "Rim");
            Center(rim, Vector2.zero, spec.Size);
            var rimImage = Component<Image>(rim.gameObject);
            rimImage.sprite = MobileControlsArt.Load("mc_button_rim");
            rimImage.color = new Color(1f, 1f, 1f, 0f);
            rimImage.raycastTarget = false;
            rim.SetAsLastSibling();

            if (label != null)
            {
                // small caption under the Interact button, read only when the button pops up
                var l = (RectTransform)label;
                l.SetParent(rt, false);
                l.anchorMin = l.anchorMax = new Vector2(0.5f, 0f);
                l.pivot = new Vector2(0.5f, 1f);
                l.anchoredPosition = new Vector2(0f, 4f);
                l.sizeDelta = new Vector2(spec.Size * 1.6f, 34f);
                var text = l.GetComponent<Text>();
                text.fontSize = 24;
                text.color = new Color32(0xF2, 0xE6, 0xCC, 0xFF);
                text.alignment = TextAnchor.UpperCenter;
                text.raycastTarget = false;
                var outline = Component<Outline>(l.gameObject);
                outline.effectColor = new Color32(0x0D, 0x09, 0x06, 0xE6);
                outline.effectDistance = new Vector2(2f, -2f);
                l.SetAsLastSibling();
            }

            var button = Component<MobileActionButton>(rt.gameObject);
            button.controlPath = spec.Path;
            button.Configure(face, iconImage, rimImage, cooldown, spec.Slot);
            button.RepeatInterval = spec.Slot == 0 ? AttackRepeat : 0f;
            EditorUtility.SetDirty(button);
            return button;
        }

        private static T Component<T>(GameObject go) where T : Component
        {
            var c = go.GetComponent<T>();
            return c != null ? c : go.AddComponent<T>();
        }

        private static RectTransform Child(Transform parent, string name)
        {
            var t = parent.Find(name);
            if (t != null) return (RectTransform)t;
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            return rt;
        }

        private static void Center(RectTransform rt, Vector2 pos, float size)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(size, size);
            rt.localScale = Vector3.one;
        }

        private static void Stretch(RectTransform rt, Vector2 min, Vector2 max)
        {
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static RectTransform Require(GameObject root, string name) =>
            PlayerContentBuilder.FindDeep(root.transform, name) as RectTransform
            ?? throw new InvalidOperationException(name + " not found in the mobile controls");
    }
}

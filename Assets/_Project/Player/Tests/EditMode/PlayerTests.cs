using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using Voxelheim.Core;
using Voxelheim.Input;
using Object = UnityEngine.Object;

namespace Voxelheim.Player.Tests
{
    internal sealed class FakeStats : IPlayerStatsProvider
    {
        public CharacterStats CurrentStats { get; private set; }
        public event Action<CharacterStats> StatsChanged;

        public FakeStats(float hp, float mp, float speed = 1f) => CurrentStats = new CharacterStats(hp, mp, 15f, 15f, speed, 0f);

        public void Set(float hp, float mp)
        {
            CurrentStats = new CharacterStats(hp, mp, 15f, 15f, 1f, 0f);
            StatsChanged?.Invoke(CurrentStats);
        }
    }

    public class DodgeStateTests
    {
        private static readonly DodgeSettings Settings = new DodgeSettings
        {
            duration = 0.45f, speed = 8f, invulnerableFrom = 0.05f, invulnerableTo = 0.35f, cooldown = 1f,
        };

        [Test]
        public void Invulnerability_only_inside_the_window()
        {
            var dodge = new DodgeState(Settings);
            Assert.IsFalse(dodge.IsInvulnerable(10f), "not invulnerable before any dodge");
            Assert.IsTrue(dodge.TryStart(10f));
            Assert.IsTrue(dodge.IsDodging(10.01f));
            Assert.IsFalse(dodge.IsInvulnerable(10.02f), "window starts after a short delay");
            Assert.IsTrue(dodge.IsInvulnerable(10.1f));
            Assert.IsTrue(dodge.IsInvulnerable(10.34f));
            Assert.IsFalse(dodge.IsInvulnerable(10.36f));
            Assert.IsTrue(dodge.IsDodging(10.4f));
            Assert.IsFalse(dodge.IsDodging(10.46f));
        }

        [Test]
        public void Dodge_has_a_cooldown()
        {
            var dodge = new DodgeState(Settings);
            Assert.IsTrue(dodge.TryStart(0f));
            Assert.IsFalse(dodge.TryStart(0.5f));
            Assert.AreEqual(0.5f, dodge.CooldownRemaining(0.5f), 1e-4f);
            Assert.IsFalse(dodge.TryStart(0.99f));
            Assert.IsTrue(dodge.TryStart(1f));
        }
    }

    public class PlayerVitalsTests
    {
        private GameObject _go;
        private PlayerVitals _vitals;
        private FakeStats _stats;

        [SetUp]
        public void SetUp()
        {
            _go = new GameObject("player");
            _vitals = _go.AddComponent<PlayerVitals>();
            _stats = new FakeStats(100f, 100f);
            _vitals.Initialize(_stats, null);
        }

        [TearDown]
        public void TearDown()
        {
            if (_go != null) Object.DestroyImmediate(_go);
        }

        private static DamageRequest Enemy(float amount) => new DamageRequest(amount, DamageType.Physical, CombatTeam.Enemy, null);

        [Test]
        public void Implements_the_core_contracts()
        {
            Assert.IsInstanceOf<IPlayerCharacter>(_vitals);
            Assert.IsInstanceOf<IDamageable>(_vitals);
            Assert.IsInstanceOf<ISaveParticipant>(_vitals);
            Assert.AreEqual(CombatTeam.Player, _vitals.Team);
            Assert.AreEqual(SaveLoadPhase.PlayerState, _vitals.Phase);
            Assert.AreSame(_go.transform, ((IPlayerCharacter)_vitals).Root);
            Assert.AreSame(_vitals, Damageables.Find(_go.transform));
        }

        [Test]
        public void Stats_change_clamps_without_refill()
        {
            _vitals.ApplyDamage(Enemy(30f));
            _vitals.CombatVitals.TrySpendMana(10f);
            VitalsSnapshot last = default;
            _vitals.VitalsChanged += s => last = s;

            _stats.Set(50f, 60f);
            Assert.AreEqual(50f, _vitals.Vitals.Health);
            Assert.AreEqual(60f, _vitals.Vitals.Mana);
            Assert.AreEqual(50f, last.MaxHealth, "HUD is notified");

            _stats.Set(130f, 150f);
            Assert.AreEqual(50f, _vitals.Vitals.Health, "no refill when max grows");
            Assert.AreEqual(60f, _vitals.Vitals.Mana);
            Assert.AreEqual(130f, _vitals.Vitals.MaxHealth);
        }

        [Test]
        public void Death_is_raised_once_and_later_damage_is_ignored()
        {
            var deaths = 0;
            _vitals.Died += () => deaths++;
            var r = _vitals.ApplyDamage(Enemy(250f));
            Assert.IsTrue(r.Killed);
            Assert.IsFalse(_vitals.IsAlive);
            Assert.AreEqual(0f, _vitals.Vitals.Health);

            var after = _vitals.ApplyDamage(Enemy(10f));
            Assert.AreEqual(0f, after.Applied);
            Assert.IsFalse(after.Killed);
            Assert.AreEqual(1, deaths);
        }

        [Test]
        public void Same_team_damage_is_ignored()
        {
            var r = _vitals.ApplyDamage(new DamageRequest(40f, DamageType.Magic, CombatTeam.Player, null));
            Assert.AreEqual(0f, r.Applied);
            Assert.AreEqual(100f, _vitals.Vitals.Health);
            Assert.IsFalse(_vitals.IsInCombat, "ignored hits do not start combat");
            _vitals.ApplyDamage(Enemy(1f));
            Assert.IsTrue(_vitals.IsInCombat);
        }

        [Test]
        public void Respawn_restores_full_hp_and_mp_and_moves_the_player()
        {
            var deaths = 0;
            _vitals.Died += () => deaths++;
            _vitals.CombatVitals.TrySpendMana(80f);
            _vitals.ApplyDamage(Enemy(999f));
            Assert.IsFalse(_vitals.IsAlive);

            var respawned = 0;
            _vitals.Respawned += () => respawned++;
            _vitals.Respawn(new Vector3(5f, 1f, -2f), Quaternion.Euler(0f, 90f, 0f));
            Assert.IsTrue(_vitals.IsAlive);
            Assert.AreEqual(100f, _vitals.Vitals.Health);
            Assert.AreEqual(100f, _vitals.Vitals.Mana);
            Assert.AreEqual(new Vector3(5f, 1f, -2f), _go.transform.position);
            Assert.AreEqual(1, respawned);

            _vitals.ApplyDamage(Enemy(999f));
            Assert.AreEqual(2, deaths, "a new life can die again (once)");
        }

        [Test]
        public void Save_round_trip_restores_hp_mp_and_pose()
        {
            _vitals.ApplyDamage(Enemy(35f));
            _vitals.CombatVitals.TrySpendMana(42f);
            _go.transform.SetPositionAndRotation(new Vector3(12.5f, 2f, -7f), Quaternion.Euler(0f, 135f, 0f));

            var data = new SaveData();
            _vitals.WriteTo(data);
            var copy = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data));

            var other = new GameObject("loaded");
            try
            {
                var loaded = other.AddComponent<PlayerVitals>();
                loaded.Initialize(new FakeStats(100f, 100f), null);
                loaded.ReadFrom(copy);
                Assert.AreEqual(65f, loaded.Vitals.Health, 1e-4f);
                Assert.AreEqual(58f, loaded.Vitals.Mana, 1e-4f);
                Assert.AreEqual(new Vector3(12.5f, 2f, -7f), other.transform.position);
                Assert.AreEqual(135f, other.transform.eulerAngles.y, 0.01f);
                Assert.AreEqual(PlayerVitals.DefaultSpawnPointId, copy.player.spawnPointId);

                loaded.ResetForNewGame();
                Assert.AreEqual(100f, loaded.Vitals.Health);
                Assert.AreEqual(100f, loaded.Vitals.Mana);
            }
            finally
            {
                Object.DestroyImmediate(other);
            }
        }

        [Test]
        public void Loading_a_save_written_while_dead_gives_a_safe_start()
        {
            var data = new SaveData();
            data.player.health = 0f;
            data.player.mana = 5f;
            _vitals.ReadFrom(data);
            Assert.IsTrue(_vitals.IsAlive);
            Assert.AreEqual(100f, _vitals.Vitals.Health);
        }
    }

    public class InputAssetTests
    {
        private const string AssetPath = "Assets/_Project/Input/VoxelheimControls.inputactions";

        private static readonly string[] RequiredPlayerActions =
        {
            "Move", "Look", "CombatSlot1", "CombatSlot2", "Jump", "Sprint", "Interact", "Dodge", "Pause", "Inventory",
            "UseHealthPotion", "UseManaPotion",
        };

        private static InputActionAsset Load()
        {
            var asset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(AssetPath);
            Assert.IsNotNull(asset, "input asset missing");
            return asset;
        }

        [Test]
        public void Contains_required_actions_with_keyboard_and_gamepad_bindings()
        {
            var asset = Load();
            foreach (var name in RequiredPlayerActions)
            {
                var action = asset.FindAction("Player/" + name, false);
                Assert.IsNotNull(action, "missing Player/" + name);
                if (name == "Move" || name == "Look") continue;
                Assert.IsTrue(action.bindings.Any(b => b.path.StartsWith("<Keyboard>") || b.path.StartsWith("<Mouse>")), name + " has no keyboard/mouse binding");
                Assert.IsTrue(action.bindings.Any(b => b.path.StartsWith("<Gamepad>")), name + " has no gamepad binding");
            }

            Assert.IsNotNull(asset.FindActionMap("UI", false), "UI map must stay");
            foreach (var ui in new[] { "Navigate", "Submit", "Cancel", "Point", "Click" })
                Assert.IsNotNull(asset.FindAction("UI/" + ui, false), "missing UI/" + ui);
        }

        [Test]
        public void No_touch_tap_attack_and_no_touch_look()
        {
            var asset = Load();
            foreach (var slot in new[] { "Player/CombatSlot1", "Player/CombatSlot2" })
                Assert.IsFalse(asset.FindAction(slot).bindings.Any(b => b.path.StartsWith("<Touchscreen>")), slot + ": touch goes through the HUD slot buttons");

            var look = asset.FindAction("Player/Look");
            Assert.IsFalse(look.bindings.Any(b => b.path.StartsWith("<Pointer>") || b.path.StartsWith("<Touchscreen>")),
                "touch look must come only from the right-half look area");
            Assert.IsTrue(look.bindings.Any(b => b.path == "<Mouse>/delta"));
        }

        [Test]
        public void Mobile_buttons_map_to_gamepad_controls_of_the_right_actions()
        {
            var asset = Load();
            Assert.IsTrue(asset.FindAction("Player/CombatSlot1").bindings.Any(b => b.path == "<Gamepad>/buttonWest"));
            Assert.IsTrue(asset.FindAction("Player/CombatSlot2").bindings.Any(b => b.path == "<Gamepad>/rightShoulder"));
            Assert.IsTrue(asset.FindAction("Player/Jump").bindings.Any(b => b.path == "<Gamepad>/buttonSouth"));
            Assert.IsTrue(asset.FindAction("Player/Dodge").bindings.Any(b => b.path == "<Gamepad>/buttonEast"));
            Assert.IsTrue(asset.FindAction("Player/Interact").bindings.Any(b => b.path == "<Gamepad>/buttonNorth"));
            Assert.IsTrue(asset.FindAction("Player/Move").bindings.Any(b => b.path == "<Gamepad>/leftStick"));
        }

        [Test]
        public void Combat_slots_are_on_keys_1_and_2_and_the_old_actions_are_gone()
        {
            var asset = Load();
            Assert.IsTrue(asset.FindAction("Player/CombatSlot1").bindings.Any(b => b.path == "<Keyboard>/1"));
            Assert.IsTrue(asset.FindAction("Player/CombatSlot2").bindings.Any(b => b.path == "<Keyboard>/2"));
            foreach (var old in new[] { "Attack", "CastFireball", "CastHeal", "Previous", "Next" })
                Assert.IsNull(asset.FindAction("Player/" + old, false), old + " duplicates a combat slot");
        }

        [Test]
        public void Asset_is_project_wide_and_the_generated_wrapper_is_current()
        {
            Assert.IsTrue(EditorBuildSettings.TryGetConfigObject("com.unity.input.settings.actions", out InputActionAsset projectWide));
            Assert.AreEqual(AssetPath, AssetDatabase.GetAssetPath(projectWide));

            var controls = new VoxelheimControls();
            try
            {
                foreach (var name in RequiredPlayerActions)
                    Assert.IsNotNull(controls.asset.FindAction("Player/" + name, false), "wrapper is stale: missing " + name);
                var playerActions = typeof(VoxelheimControls).GetNestedType("PlayerActions");
                Assert.IsNotNull(playerActions.GetProperty("Dodge"), "wrapper has no typed Dodge property");
                Assert.IsNotNull(playerActions.GetProperty("CombatSlot1"));
                Assert.IsNotNull(playerActions.GetProperty("CombatSlot2"));
                Assert.IsNull(controls.asset.FindAction("Player/Attack", false), "wrapper is stale: Attack was replaced by the combat slots");
                Assert.IsTrue(string.IsNullOrEmpty(controls.asset.FindAction("Player/Interact").interactions), "wrapper is stale: Interact still has an interaction");
            }
            finally
            {
                Object.DestroyImmediate(controls.asset); // the generated Dispose() uses Destroy, not allowed in edit mode
            }
        }

        [Test]
        public void Interact_is_a_plain_press_so_one_tap_is_one_interaction()
        {
            var interact = Load().FindAction("Player/Interact");
            Assert.AreEqual(InputActionType.Button, interact.type);
            Assert.IsTrue(string.IsNullOrEmpty(interact.interactions), "no Hold: a short tap on the mobile button must trigger Interact");
            foreach (var binding in interact.bindings) Assert.IsTrue(string.IsNullOrEmpty(binding.interactions), binding.path);
        }
    }

    public class PresentationRulesTests
    {
        [Test]
        public void Mobile_controls_show_only_on_touch_devices_by_default()
        {
            Assert.IsTrue(MobileControlsVisibility.ShouldShow(MobileControlsVisibility.Mode.Auto, true, false));
            Assert.IsTrue(MobileControlsVisibility.ShouldShow(MobileControlsVisibility.Mode.Auto, false, true));
            Assert.IsFalse(MobileControlsVisibility.ShouldShow(MobileControlsVisibility.Mode.Auto, false, false));
            Assert.IsTrue(MobileControlsVisibility.ShouldShow(MobileControlsVisibility.Mode.AlwaysShow, false, false));
            Assert.IsFalse(MobileControlsVisibility.ShouldShow(MobileControlsVisibility.Mode.AlwaysHide, true, true));
        }

        [Test]
        public void Race_ids_map_to_model_part_prefixes()
        {
            Assert.AreEqual("human_", HeroAppearance.PartPrefix("race.human"));
            Assert.AreEqual("elf_", HeroAppearance.PartPrefix("race.elf"));
            Assert.AreEqual("orc_", HeroAppearance.PartPrefix("race.orc"));
            Assert.AreEqual("human_", HeroAppearance.PartPrefix(null));
        }

        [Test]
        public void Hero_prefab_is_wired_when_built()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Player/Prefabs/PlayerHero.prefab");
            if (prefab == null) Assert.Ignore("PlayerHero.prefab not built yet (run PlayerContentBuilder.BuildAll)");
            Assert.IsNotNull(prefab.GetComponent<PlayerVitals>());
            Assert.IsNotNull(prefab.GetComponent<CharacterController>());
            var model = prefab.transform.Find("Model");
            Assert.IsNotNull(model.GetComponent<Animator>().runtimeAnimatorController);
            Assert.IsNotNull(model.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "WeaponSocket"));
            var active = model.GetComponentsInChildren<Renderer>(false).Select(r => r.name).ToArray();
            Assert.IsTrue(active.All(n => n.StartsWith("human_")), "default look is human only: " + string.Join(",", active));
        }
    }
}

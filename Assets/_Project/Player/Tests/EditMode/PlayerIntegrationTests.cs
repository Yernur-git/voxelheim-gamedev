using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Voxelheim.Combat;
using Voxelheim.Core;
using Voxelheim.Player.Testing;
using Object = UnityEngine.Object;

namespace Voxelheim.Player.Tests
{
    /// <summary>Stage-2 contracts: IPlayerCharacter.Teleport, IConsumableUser, Damageables lookup, saves.</summary>
    public class PlayerTeleportTests
    {
        private GameObject _go;
        private PlayerVitals _vitals;

        [SetUp]
        public void SetUp()
        {
            _go = new GameObject("player");
            _vitals = _go.AddComponent<PlayerVitals>();
            _vitals.Initialize(new FakeStats(100f, 100f), null);
        }

        [TearDown]
        public void TearDown()
        {
            if (_go != null) Object.DestroyImmediate(_go);
        }

        private static DamageRequest Enemy(float amount) => new DamageRequest(amount, DamageType.Physical, CombatTeam.Enemy, null);

        private static void SetField<T>(object target, string name, T value)
        {
            var field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, name);
            field.SetValue(target, value);
        }

        [Test]
        public void Teleport_sets_the_pose_keeps_hp_mp_and_raises_no_vitals_event()
        {
            _vitals.ApplyDamage(Enemy(35f));
            _vitals.CombatVitals.TrySpendMana(42f);
            var events = 0;
            _vitals.VitalsChanged += _ => events++;

            IPlayerCharacter player = _vitals;
            player.Teleport(new Vector3(4f, 1.5f, -9f), Quaternion.Euler(0f, 210f, 0f));

            Assert.AreEqual(new Vector3(4f, 1.5f, -9f), _go.transform.position);
            Assert.AreEqual(210f, _go.transform.eulerAngles.y, 0.01f);
            Assert.AreEqual(65f, player.Vitals.Health, 1e-4f);
            Assert.AreEqual(58f, player.Vitals.Mana, 1e-4f);
            Assert.AreEqual(0, events, "Teleport never raises VitalsChanged");
            Assert.IsTrue(_vitals.IsAlive);
        }

        [Test]
        public void Teleport_is_ignored_while_dead()
        {
            _go.transform.position = new Vector3(1f, 0f, 1f);
            _vitals.ApplyDamage(Enemy(999f));
            Assert.IsFalse(_vitals.IsAlive);
            var events = 0;
            _vitals.VitalsChanged += _ => events++;

            _vitals.Teleport(new Vector3(50f, 0f, 50f), Quaternion.identity);

            Assert.AreEqual(new Vector3(1f, 0f, 1f), _go.transform.position);
            Assert.IsFalse(_vitals.IsAlive, "teleport never revives");
            Assert.AreEqual(0f, _vitals.Vitals.Health);
            Assert.AreEqual(0, events);

            _vitals.Respawn(new Vector3(2f, 0f, 2f), Quaternion.identity);
            Assert.AreEqual(100f, _vitals.Vitals.Health, "the death coordinator's path stays Respawn");
            _vitals.Teleport(new Vector3(3f, 0f, 3f), Quaternion.identity);
            Assert.AreEqual(new Vector3(3f, 0f, 3f), _go.transform.position, "works again after respawn");
        }

        [Test]
        public void Camera_snaps_behind_the_player_after_teleport_respawn_and_load()
        {
            var cameraGo = new GameObject("camera");
            try
            {
                var orbit = cameraGo.AddComponent<ThirdPersonCamera>();
                orbit.Target = _go.transform;
                // Edit mode does not call OnEnable for runtime components: do what the engine does in play mode.
                typeof(ThirdPersonCamera).GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(orbit, null);

                void AssertBehind(float yaw, string what)
                {
                    Assert.AreEqual(yaw, Mathf.Repeat(orbit.Yaw, 360f), 0.01f, what + ": camera yaw follows the player's yaw");
                    var toPlayer = _go.transform.position - cameraGo.transform.position;
                    toPlayer.y = 0f;
                    Assert.Greater(Vector3.Dot(toPlayer.normalized, _go.transform.forward), 0.99f, what + ": camera is behind, looking forward");
                }

                SetField(orbit, "_yaw", 0f); // player looked around before the jump
                _vitals.Teleport(new Vector3(20f, 0f, 5f), Quaternion.Euler(0f, 180f, 0f));
                AssertBehind(180f, "teleport");

                SetField(orbit, "_yaw", 30f);
                _vitals.ApplyDamage(Enemy(999f));
                _vitals.Respawn(new Vector3(-3f, 0f, 8f), Quaternion.Euler(0f, 90f, 0f));
                AssertBehind(90f, "respawn");

                SetField(orbit, "_yaw", 300f);
                var save = new SaveData();
                _go.transform.SetPositionAndRotation(new Vector3(1f, 0f, 1f), Quaternion.Euler(0f, 270f, 0f));
                _vitals.WriteTo(save);
                _go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                _vitals.ReadFrom(save);
                AssertBehind(270f, "save load");
            }
            finally
            {
                Object.DestroyImmediate(cameraGo);
            }
        }

        [Test]
        public void Teleport_clears_motor_velocity_and_keeps_the_controller_enabled()
        {
            var go = new GameObject("hero", typeof(CharacterController));
            try
            {
                var vitals = go.AddComponent<PlayerVitals>();
                var motor = go.AddComponent<PlayerMotor>();
                vitals.Initialize(new FakeStats(100f, 100f), null);
                SetField(motor, "_planarVelocity", new Vector3(3f, 0f, 4f));
                SetField(motor, "_verticalVelocity", -12f);
                motor.AddKnockback(new Vector3(5f, 0f, 0f));
                Assert.AreEqual(-12f, motor.VerticalVelocity);

                vitals.Teleport(new Vector3(7f, 2f, 7f), Quaternion.Euler(0f, 45f, 0f));

                Assert.AreEqual(new Vector3(7f, 2f, 7f), go.transform.position);
                Assert.AreEqual(45f, go.transform.eulerAngles.y, 0.01f);
                Assert.AreEqual(Vector3.zero, motor.PlanarVelocity);
                Assert.AreEqual(0f, motor.VerticalVelocity, "vertical velocity is cleared too (no fall damage carry-over)");
                Assert.AreEqual(Vector3.zero, motor.Knockback);
                Assert.IsTrue(go.GetComponent<CharacterController>().enabled);
                Assert.IsFalse(motor.IsDodging);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Save_load_moves_through_the_teleport_routine()
        {
            var source = new GameObject("source");
            var target = new GameObject("target", typeof(CharacterController));
            try
            {
                var a = source.AddComponent<PlayerVitals>();
                a.Initialize(new FakeStats(100f, 100f), null);
                a.ApplyDamage(Enemy(20f));
                source.transform.SetPositionAndRotation(new Vector3(-6f, 3f, 11f), Quaternion.Euler(0f, 300f, 0f));
                var data = new SaveData();
                a.WriteTo(data);
                Assert.AreEqual(SaveData.CurrentVersion, data.version);
                var json = JsonUtility.ToJson(data);
                var copy = JsonUtility.FromJson<SaveData>(json);
                Assert.IsTrue(copy.player.hasPosition);

                var b = target.AddComponent<PlayerVitals>();
                var motor = target.AddComponent<PlayerMotor>();
                b.Initialize(new FakeStats(100f, 100f), null);
                SetField(motor, "_verticalVelocity", -20f);
                b.ReadFrom(copy);

                Assert.AreEqual(80f, b.Vitals.Health, 1e-4f);
                Assert.AreEqual(100f, b.Vitals.Mana, 1e-4f);
                Assert.AreEqual(new Vector3(-6f, 3f, 11f), target.transform.position);
                Assert.AreEqual(300f, target.transform.eulerAngles.y, 0.01f);
                Assert.AreEqual(0f, motor.VerticalVelocity, "load clears velocity like Teleport");
                Assert.IsTrue(target.GetComponent<CharacterController>().enabled);
            }
            finally
            {
                Object.DestroyImmediate(source);
                Object.DestroyImmediate(target);
            }
        }

        [Test]
        public void Load_without_a_position_keeps_the_current_pose()
        {
            _go.transform.position = new Vector3(8f, 0f, 8f);
            var data = new SaveData();
            data.player.health = 50f;
            data.player.mana = 10f;
            data.player.hasPosition = false;
            _vitals.ReadFrom(data);
            Assert.AreEqual(new Vector3(8f, 0f, 8f), _go.transform.position);
            Assert.AreEqual(50f, _vitals.Vitals.Health);
        }
    }

    public class PotionConsumableTests
    {
        private GameObject _player, _services;
        private PlayerVitals _vitals;
        private PotionUser _potions;
        private StubInventory _inventory;
        private string _usedId;
        private ConsumableEffect? _used;
        private int _usedEvents;

        [SetUp]
        public void SetUp()
        {
            _player = new GameObject("player");
            _vitals = _player.AddComponent<PlayerVitals>();
            _vitals.Initialize(new FakeStats(100f, 100f), null);
            _potions = _player.AddComponent<PotionUser>();
            _services = new GameObject("services");
            _inventory = _services.AddComponent<StubInventory>();
            _potions.SetSources(_inventory);
            _used = null;
            _usedEvents = 0;
            _potions.ConsumableUsed += (id, effect) =>
            {
                _usedId = id;
                _used = effect;
                _usedEvents++;
            };
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_player);
            Object.DestroyImmediate(_services);
        }

        private IConsumableUser User => _potions;

        private static DamageRequest Enemy(float amount) => new DamageRequest(amount, DamageType.Physical, CombatTeam.Enemy, null);

        [Test]
        public void The_player_prefab_object_implements_IConsumableUser()
        {
            Assert.IsInstanceOf<IConsumableUser>(_potions);
            Assert.AreSame(_potions, new InterfaceRef<IConsumableUser>(_player).Value, "an InterfaceRef to the player object finds it");
        }

        [Test]
        public void Used_reports_the_capped_restored_values()
        {
            _vitals.ApplyDamage(Enemy(20f)); // 80/100 HP; the potion restores 50
            Assert.AreEqual(ConsumableUseResult.Used, User.TryUseConsumable(CombatIds.HealthPotion, out var inv));
            Assert.AreEqual(InventoryResult.Success, inv);
            Assert.AreEqual(100f, _vitals.Vitals.Health);
            Assert.AreEqual(2, _inventory.GetCount(CombatIds.HealthPotion));
            Assert.AreEqual(1, _usedEvents);
            Assert.AreEqual(CombatIds.HealthPotion, _usedId);
            Assert.AreEqual(20f, _used.Value.RestoreHealth, 1e-4f, "capped, not the potion's 50");
            Assert.AreEqual(0f, _used.Value.RestoreMana, 1e-4f);

            _vitals.CombatVitals.TrySpendMana(25f); // 75/100 MP; the potion restores 40
            Assert.AreEqual(ConsumableUseResult.Used, User.TryUseConsumable(CombatIds.ManaPotion, out _));
            Assert.AreEqual(25f, _used.Value.RestoreMana, 1e-4f);
            Assert.AreEqual(0f, _used.Value.RestoreHealth, 1e-4f);
            Assert.AreEqual(2, _usedEvents);
        }

        [Test]
        public void Dead_player_does_not_touch_the_inventory()
        {
            _vitals.ApplyDamage(Enemy(999f));
            Assert.AreEqual(ConsumableUseResult.Dead, User.TryUseConsumable(CombatIds.HealthPotion, out var inv));
            Assert.AreEqual(InventoryResult.InvalidItem, inv, "the inventory was not asked");
            Assert.AreEqual(0, _inventory.ConsumeCalls);
            Assert.AreEqual(3, _inventory.GetCount(CombatIds.HealthPotion));
            Assert.AreEqual(0, _usedEvents);
            Assert.IsFalse(_vitals.IsAlive);
        }

        [Test]
        public void Full_hp_and_mp_does_not_touch_the_inventory()
        {
            var events = 0;
            _vitals.VitalsChanged += _ => events++;
            Assert.AreEqual(ConsumableUseResult.AlreadyFull, User.TryUseConsumable(CombatIds.HealthPotion, out var inv));
            Assert.AreEqual(InventoryResult.InvalidItem, inv);
            Assert.AreEqual(0, _inventory.ConsumeCalls);
            Assert.AreEqual(3, _inventory.GetCount(CombatIds.HealthPotion));
            Assert.AreEqual(0, _usedEvents);
            Assert.AreEqual(0, events);
        }

        [Test]
        public void Health_potion_at_full_hp_is_refused_even_with_mana_missing()
        {
            _vitals.CombatVitals.TrySpendMana(60f); // HP 100/100, MP 40/100
            var events = 0;
            _vitals.VitalsChanged += _ => events++;

            Assert.AreEqual(ConsumableUseResult.AlreadyFull, User.TryUseConsumable(CombatIds.HealthPotion, out var inv));
            Assert.AreEqual(InventoryResult.InvalidItem, inv, "the inventory was not asked to consume");
            Assert.AreEqual(0, _inventory.ConsumeCalls, "TryConsume never called");
            Assert.AreEqual(3, _inventory.GetCount(CombatIds.HealthPotion), "inventory untouched");
            Assert.AreEqual(40f, _vitals.Vitals.Mana, 1e-4f, "MP unchanged");
            Assert.AreEqual(0, _usedEvents);
            Assert.AreEqual(0, events);
        }

        [Test]
        public void Mana_potion_at_full_mp_is_refused_even_with_health_missing()
        {
            _vitals.ApplyDamage(Enemy(30f)); // HP 70/100, MP 100/100
            var events = 0;
            _vitals.VitalsChanged += _ => events++;

            Assert.AreEqual(ConsumableUseResult.AlreadyFull, User.TryUseConsumable(CombatIds.ManaPotion, out var inv));
            Assert.AreEqual(InventoryResult.InvalidItem, inv);
            Assert.AreEqual(0, _inventory.ConsumeCalls, "TryConsume never called");
            Assert.AreEqual(3, _inventory.GetCount(CombatIds.ManaPotion), "inventory untouched");
            Assert.AreEqual(70f, _vitals.Vitals.Health, 1e-4f, "HP unchanged");
            Assert.AreEqual(0, _usedEvents);
            Assert.AreEqual(0, events);

            // The same potion is used as soon as it restores something.
            _vitals.CombatVitals.TrySpendMana(10f);
            Assert.AreEqual(ConsumableUseResult.Used, User.TryUseConsumable(CombatIds.ManaPotion, out _));
            Assert.AreEqual(1, _inventory.ConsumeCalls);
            Assert.AreEqual(2, _inventory.GetCount(CombatIds.ManaPotion));
        }

        [Test]
        public void No_inventory_wired()
        {
            var bare = new GameObject("bare");
            try
            {
                var vitals = bare.AddComponent<PlayerVitals>();
                vitals.Initialize(new FakeStats(100f, 100f), null);
                vitals.ApplyDamage(Enemy(10f));
                IConsumableUser user = bare.AddComponent<PotionUser>();
                Assert.AreEqual(ConsumableUseResult.NoInventory, user.TryUseConsumable(CombatIds.HealthPotion, out var inv));
                Assert.AreEqual(InventoryResult.InvalidItem, inv);
                Assert.AreEqual(90f, vitals.Vitals.Health);
            }
            finally
            {
                Object.DestroyImmediate(bare);
            }
        }

        [Test]
        public void Inventory_refusal_reports_the_inventory_reason_and_changes_nothing()
        {
            _vitals.ApplyDamage(Enemy(40f));

            _inventory.SetCount(CombatIds.HealthPotion, 0);
            Assert.AreEqual(ConsumableUseResult.InventoryRefused, User.TryUseConsumable(CombatIds.HealthPotion, out var empty));
            Assert.AreEqual(InventoryResult.NotEnoughItems, empty);

            Assert.AreEqual(ConsumableUseResult.InventoryRefused, User.TryUseConsumable(CombatIds.Sword, out var weapon));
            Assert.AreEqual(InventoryResult.NotConsumable, weapon);

            Assert.AreEqual(ConsumableUseResult.InventoryRefused, User.TryUseConsumable("item.unknown_thing", out var unknown));
            Assert.AreEqual(InventoryResult.InvalidItem, unknown);

            Assert.AreEqual(60f, _vitals.Vitals.Health);
            Assert.AreEqual(1, _inventory.GetCount(CombatIds.Sword));
            Assert.AreEqual(0, _usedEvents, "never raised for a refused use");
        }

        [Test]
        public void Every_potion_result_maps_to_a_consumable_result()
        {
            Assert.AreEqual(ConsumableUseResult.Used, PotionUser.ToConsumableResult(PotionUseResult.Used));
            Assert.AreEqual(ConsumableUseResult.Dead, PotionUser.ToConsumableResult(PotionUseResult.Dead));
            Assert.AreEqual(ConsumableUseResult.AlreadyFull, PotionUser.ToConsumableResult(PotionUseResult.AlreadyFull));
            Assert.AreEqual(ConsumableUseResult.NoInventory, PotionUser.ToConsumableResult(PotionUseResult.NoInventory));
            Assert.AreEqual(ConsumableUseResult.InventoryRefused, PotionUser.ToConsumableResult(PotionUseResult.InventoryRefused));
            Assert.AreEqual(System.Enum.GetValues(typeof(PotionUseResult)).Length, System.Enum.GetValues(typeof(ConsumableUseResult)).Length);
        }
    }

    public class DamageableLookupTests
    {
        [Test]
        public void Player_hit_collider_finds_PlayerVitals_on_the_root()
        {
            var root = new GameObject("player");
            try
            {
                var vitals = root.AddComponent<PlayerVitals>();
                vitals.Initialize(new FakeStats(100f, 100f), null);
                var child = new GameObject("hitbox", typeof(BoxCollider));
                child.transform.SetParent(root.transform, false);
                var col = child.GetComponent<BoxCollider>();

                Assert.AreSame(((IPlayerCharacter)vitals).Root.gameObject, root);
                Assert.AreSame(vitals, Damageables.Find(col));
                Assert.AreSame(vitals, Damageables.FindHostile(col, CombatTeam.Enemy));
                Assert.IsNull(Damageables.FindHostile(col, CombatTeam.Player), "own team");
                vitals.ApplyDamage(new DamageRequest(999f, DamageType.Physical, CombatTeam.Enemy, null));
                Assert.IsNull(Damageables.FindHostile(col, CombatTeam.Enemy), "dead");
                Assert.AreSame(vitals, Damageables.Find(col), "Find still returns the corpse");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void Player_prefab_has_PlayerVitals_on_the_root_and_every_collider_resolves_to_it()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Player/Prefabs/PlayerHero.prefab");
            if (prefab == null) Assert.Ignore("PlayerHero.prefab not built yet");
            // An instance, because GetComponentInParent skips the (inactive-in-hierarchy) prefab asset.
            var hero = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            try
            {
                var vitals = hero.GetComponent<PlayerVitals>();
                Assert.IsNotNull(vitals, "PlayerVitals sits on the prefab root");
                Assert.AreSame(hero.transform, ((IPlayerCharacter)vitals).Root);
                Assert.AreEqual(1, hero.GetComponentsInChildren<IDamageable>(true).Length, "exactly one damageable");
                var colliders = hero.GetComponentsInChildren<Collider>(true);
                Assert.IsNotEmpty(colliders);
                foreach (var col in colliders) Assert.AreSame(vitals, Damageables.Find(col), col.name);
                Assert.IsNotNull(hero.GetComponent<PotionUser>(), "IConsumableUser on the same object");
            }
            finally
            {
                Object.DestroyImmediate(hero);
            }
        }
    }

    public class MobileControlsIntegrationTests
    {
        private const string MobilePrefabPath = "Assets/_Project/Player/Prefabs/MobileControls.prefab";
        private const string FontBoldPath = "Assets/_Project/Shared/Fonts/NotoSans/NotoSans-Bold.ttf";

        [Test]
        public void Interact_button_shows_only_with_a_focus_when_a_focus_is_wired()
        {
            Assert.IsTrue(InteractButtonVisibility.ShouldShow(false, null), "no focus wired: stage-1 behaviour");
            Assert.IsFalse(InteractButtonVisibility.ShouldShow(true, null));
            Assert.IsTrue(InteractButtonVisibility.ShouldShow(true, new StubInteractionFocus.StubInteractable()));

            var root = new GameObject("controls");
            var button = new GameObject("InteractButton");
            button.transform.SetParent(root.transform, false);
            try
            {
                var visibility = root.AddComponent<InteractButtonVisibility>();
                visibility.Button = button;
                visibility.Refresh();
                Assert.IsTrue(button.activeSelf, "visible without a focus source");

                var focus = root.AddComponent<StubInteractionFocus>();
                focus.SetCurrent(null);
                visibility.SetSource(focus);
                Assert.IsFalse(button.activeSelf, "hidden: nothing in range");

                var npc = new StubInteractionFocus.StubInteractable();
                focus.SetCurrent(npc);
                Assert.IsTrue(button.activeSelf, "shown through CurrentChanged");
                focus.SetCurrent(null);
                Assert.IsFalse(button.activeSelf);

                visibility.SetSource(null);
                Assert.IsTrue(button.activeSelf, "unwired again: always visible");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void Stub_focus_raises_CurrentChanged_only_on_change()
        {
            var go = new GameObject("focus");
            try
            {
                var focus = go.AddComponent<StubInteractionFocus>();
                Assert.IsNotNull(focus.Current, "focused on start by default");
                var changes = 0;
                focus.CurrentChanged += _ => changes++;
                focus.Toggle();
                Assert.IsNull(focus.Current);
                focus.SetCurrent(null);
                Assert.AreEqual(1, changes);
                focus.Toggle();
                Assert.IsNotNull(focus.Current);
                Assert.AreEqual(2, changes);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Local_table_reader_returns_each_language_and_falls_back()
        {
            const string json = "{\"entries\":[{\"key\":\"ui.mobile_controls.jump\",\"en\":\"Jump\",\"ru\":\"Прыжок\",\"kk\":\"Секіру\"}," +
                                "{\"key\":\"ui.mobile_controls.heal\",\"en\":\"Heal\",\"ru\":\"\",\"kk\":\"\"}]}";
            var table = PlayerLocalizationTable.Parse(json);
            Assert.AreEqual("Секіру", PlayerLocalizationTable.Get(table, "ui.mobile_controls.jump", "kk", "x"));
            Assert.AreEqual("Прыжок", PlayerLocalizationTable.Get(table, "ui.mobile_controls.jump", "ru-RU", "x"));
            Assert.AreEqual("Jump", PlayerLocalizationTable.Get(table, "ui.mobile_controls.jump", "de", "x"));
            Assert.AreEqual("Heal", PlayerLocalizationTable.Get(table, "ui.mobile_controls.heal", "kk", "x"), "missing language -> English");
            Assert.AreEqual("x", PlayerLocalizationTable.Get(table, "ui.mobile_controls.nope", "kk", "x"), "missing key -> fallback");
            Assert.IsEmpty(PlayerLocalizationTable.Parse("not json"));
            Assert.AreEqual("ru", PlayerLocalizationTable.FromSystemLanguage(SystemLanguage.Russian));
            Assert.AreEqual("en", PlayerLocalizationTable.FromSystemLanguage(SystemLanguage.German));
        }

        [Test]
        public void Player_table_has_all_three_languages_for_every_key()
        {
            var table = PlayerLocalizationTable.Loaded;
            Assert.IsNotEmpty(table, "Resources/Localization/player.json");
            foreach (var entry in table.Values)
            {
                Assert.IsFalse(string.IsNullOrEmpty(entry.en), entry.key + " en");
                Assert.IsFalse(string.IsNullOrEmpty(entry.ru), entry.key + " ru");
                Assert.IsFalse(string.IsNullOrEmpty(entry.kk), entry.key + " kk");
                Assert.IsTrue(LocalizationKeys.IsAllowedInArea(entry.key, "Player"), entry.key + " belongs to Player & Combat");
            }

            foreach (var id in new[] { CombatIds.Fireball, CombatIds.Heal })
            {
                Assert.IsTrue(table.ContainsKey(LocalizationKeys.NameOf(id)), LocalizationKeys.NameOf(id));
                Assert.IsTrue(table.ContainsKey(LocalizationKeys.DescriptionOf(id)), LocalizationKeys.DescriptionOf(id));
            }
        }

        [Test]
        public void Mobile_prefab_labels_use_noto_sans_and_localized_keys()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MobilePrefabPath);
            if (prefab == null) Assert.Ignore("MobileControls.prefab not built yet");
            var font = AssetDatabase.LoadAssetAtPath<Font>(FontBoldPath);
            Assert.IsNotNull(font);

            var labels = prefab.GetComponent<MobileControlLabels>();
            Assert.IsNotNull(labels, "MobileControlLabels on the prefab root");
            var texts = prefab.GetComponentsInChildren<Text>(true);
            // Final polish: the controls carry pixel icons and no permanent text; only the contextual Interact button
            // (shown while something is in reach) keeps its localized caption. Was: Jump, Dodge, Interact labels.
            Assert.AreEqual(1, texts.Length, "only the Interact caption");
            Assert.AreEqual("InteractButton", texts[0].transform.parent.name);
            foreach (var iconOnly in new[] { "JumpButton", "DodgeButton", "AttackSlotButton", "MagicSlotButton" })
            {
                var button = prefab.GetComponentsInChildren<MobileActionButton>(true).FirstOrDefault(b => b.name == iconOnly);
                Assert.IsNotNull(button, iconOnly);
                Assert.IsNotNull(button.Icon != null ? button.Icon.sprite : null, iconOnly + " has a pixel icon");
            }
            foreach (var removed in new[] { "AttackButton", "FireballButton", "HealButton" })
                Assert.IsFalse(prefab.GetComponentsInChildren<Transform>(true).Any(t => t.name == removed), removed + " duplicates a combat slot button");
            Assert.AreEqual(texts.Length, labels.Labels.Length);
            foreach (var text in texts)
            {
                Assert.AreSame(font, text.font, text.transform.parent.name + " uses Noto Sans");
                var label = labels.Labels.FirstOrDefault(l => l.text == text);
                Assert.IsNotNull(label.text, text.transform.parent.name + " has a key");
                StringAssert.StartsWith("ui.mobile_controls.", label.key);
                Assert.IsTrue(PlayerLocalizationTable.Loaded.ContainsKey(label.key), label.key);
                Assert.AreEqual(PlayerLocalizationTable.Get(label.key, "en", null), text.text, "English fallback stored in the prefab");
            }

            var visibility = prefab.GetComponent<InteractButtonVisibility>();
            Assert.IsNotNull(visibility);
            Assert.AreEqual("InteractButton", visibility.Button.name);
        }

        [Test]
        public void Labels_switch_language_at_runtime()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MobilePrefabPath);
            if (prefab == null) Assert.Ignore("MobileControls.prefab not built yet");
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            try
            {
                var labels = instance.GetComponent<MobileControlLabels>();
                labels.SetLanguage("kk");
                var interact = labels.Labels.First(l => l.key == "ui.mobile_controls.interact");
                Assert.AreEqual("Әрекет", interact.text.text);
                labels.SetLanguage("ru");
                Assert.AreEqual("Действие", interact.text.text);
                labels.SetLanguage("en");
                Assert.AreEqual("Use", interact.text.text);
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        [Test]
        public void Labels_follow_the_wired_language_source()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MobilePrefabPath);
            if (prefab == null) Assert.Ignore("MobileControls.prefab not built yet");
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            var sourceGo = new GameObject("language");
            try
            {
                var source = sourceGo.AddComponent<StubLanguageSource>();
                var labels = instance.GetComponent<MobileControlLabels>();
                var interact = labels.Labels.First(l => l.key == "ui.mobile_controls.interact");

                labels.SetLanguage("ru"); // the stage-2 field: used only while no source is wired
                Assert.AreEqual("Действие", interact.text.text);

                labels.SetLanguageSource(source);
                Assert.AreEqual("en", labels.Language, "a wired source wins over the field");
                Assert.AreEqual("Use", interact.text.text);

                Assert.IsTrue(source.SetLanguage("kk"));
                Assert.AreEqual("Әрекет", interact.text.text, "switches on LanguageChanged");
                Assert.IsTrue(source.SetLanguage("en"));
                Assert.AreEqual("Use", interact.text.text, "and back");

                labels.SetLanguageSource(null);
                Assert.AreEqual("Действие", interact.text.text, "fallback to the field when unwired");
                source.SetLanguage("kk");
                Assert.AreEqual("Действие", interact.text.text, "no longer subscribed");
            }
            finally
            {
                Object.DestroyImmediate(instance);
                Object.DestroyImmediate(sourceGo);
            }
        }
    }
}

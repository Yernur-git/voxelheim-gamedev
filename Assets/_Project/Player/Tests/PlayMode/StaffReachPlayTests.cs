#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Voxelheim.Combat;
using Voxelheim.Combat.Testing;
using Voxelheim.Core;
using Voxelheim.Player.Testing;

namespace Voxelheim.Player.PlayModeTests
{
    /// <summary>
    /// The staffs reach 12 m. In a walled dungeon room the weapon's sweep sphere overlaps dozens of wall colliders;
    /// every enemy in reach must still be hit (a fixed 24-collider buffer used to fill up and drop enemies: the mage
    /// elf landed 4 hits in 59 presses on ruins floor 1).
    /// </summary>
    public class StaffReachPlayTests
    {
        private readonly List<GameObject> _spawned = new List<GameObject>();

        [UnitySetUp]
        public IEnumerator EmptyScene()
        {
            var scene = SceneManager.CreateScene("StaffReachTest_" + Time.frameCount);
            SceneManager.SetActiveScene(scene);
            for (var i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                var other = SceneManager.GetSceneAt(i);
                if (other != scene && other.isLoaded && !other.name.StartsWith("InitTestScene", System.StringComparison.Ordinal)) yield return SceneManager.UnloadSceneAsync(other);
            }
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _spawned)
                if (go != null) UnityEngine.Object.Destroy(go);
            _spawned.Clear();
        }

        private GameObject Spawn(GameObject go)
        {
            _spawned.Add(go);
            return go;
        }

        [UnityTest]
        public IEnumerator A_staff_swing_hits_every_enemy_in_reach_among_many_walls()
        {
            var ground = Spawn(GameObject.CreatePrimitive(PrimitiveType.Plane));
            ground.transform.localScale = new Vector3(5f, 1f, 5f);
            var services = Spawn(new GameObject("stubs"));
            var progression = services.AddComponent<StubProgression>();
            var formula = services.AddComponent<StubDamageFormula>();
            var inventory = new StaffInventory();

            // 40 wall blocks around the hero, all inside the 12 m reach (a ruins floor has 55 wall colliders).
            for (var i = 0; i < 40; i++)
            {
                var angle = i * Mathf.PI * 2f / 40f;
                var wall = Spawn(GameObject.CreatePrimitive(PrimitiveType.Cube));
                wall.name = "Wall_" + i;
                wall.transform.position = new Vector3(Mathf.Cos(angle) * 11f, 1f, Mathf.Sin(angle) * 11f);
            }

            var hero = Spawn(UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Player/Prefabs/PlayerHero.prefab"),
                Vector3.zero, Quaternion.identity));
            hero.GetComponent<PlayerController>().enabled = false; // the test drives the attack directly
            hero.GetComponent<PlayerVitals>().Initialize(progression, formula);
            var melee = hero.GetComponent<MeleeAttacker>();
            melee.SetSources(inventory, formula);

            // 40 enemies in front of the hero (inside the 70 degree half arc), 3 to 9 m away: the sweep must hit
            // every one of them once, whatever order the physics query returns the colliders in.
            var dummyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Combat/Prefabs/TrainingDummy.prefab");
            var dummies = new List<TrainingDummy>();
            for (var i = 0; i < 40; i++)
            {
                var angle = Mathf.Lerp(-50f, 50f, (i % 10) / 9f) * Mathf.Deg2Rad;
                var distance = 3f + 2f * (i / 10);
                var go = Spawn(UnityEngine.Object.Instantiate(dummyPrefab,
                    new Vector3(Mathf.Sin(angle) * distance, 0f, Mathf.Cos(angle) * distance), Quaternion.Euler(0f, 180f, 0f)));
                var dummy = go.GetComponent<TrainingDummy>();
                dummy.SetFormula(formula);
                dummies.Add(dummy);
            }

            Physics.SyncTransforms();
            yield return new WaitForSeconds(0.2f);

            var overlapping = Physics.OverlapSphere(hero.transform.position + Vector3.up * 0.9f, 12f, ~0, QueryTriggerInteraction.Collide).Length;
            Assert.Greater(overlapping, 64, "the sweep sphere overlaps far more colliders than the old 24-collider buffer held");

            Assert.IsTrue(melee.TryAttack(), "staff swing");
            yield return new WaitForSeconds(0.6f);
            var hit = dummies.Count(d => d.HitCount == 1);
            Debug.Log($"STAFF_REACH overlapping={overlapping} hit={hit}/{dummies.Count}");
            Assert.AreEqual(dummies.Count, hit, "every enemy within the staff's reach is hit once");
            Assert.AreEqual(DamageType.Magic, inventory.Weapon.DamageType);
        }

        /// <summary>Only the equipped magic staff matters here (range 12 m, like item.staff / item.rune_staff).</summary>
        private sealed class StaffInventory : IInventory
        {
            public readonly WeaponInfo Weapon = new WeaponInfo(CombatIds.Staff, 14f, DamageType.Magic, 12f, 0.9f);
            public int Gold => 0;
            public IReadOnlyList<ItemStack> Items => Array.Empty<ItemStack>();
            public int GetCount(string itemId) => itemId == CombatIds.Staff ? 1 : 0;
            public bool CanAdd(string itemId, int quantity) => false;
            public InventoryResult TryAdd(string itemId, int quantity) => InventoryResult.InvalidItem;
            public InventoryResult TryRemove(string itemId, int quantity) => InventoryResult.InvalidItem;
            public void AddGold(int amount) { }
            public string EquippedWeaponId => CombatIds.Staff;

            public bool TryGetEquippedWeapon(out WeaponInfo weapon)
            {
                weapon = Weapon;
                return true;
            }

            public InventoryResult TryEquipWeapon(string itemId) => itemId == CombatIds.Staff ? InventoryResult.Success : InventoryResult.NotEquippable;

            public InventoryResult TryConsume(string itemId, out ConsumableEffect effect)
            {
                effect = default;
                return InventoryResult.InvalidItem;
            }

            public bool TryGetConsumableEffect(string itemId, out ConsumableEffect effect)
            {
                effect = default;
                return false;
            }

            public InventoryResult TryBuy(string itemId, int quantity) => InventoryResult.InvalidItem;
            public InventoryResult TrySell(string itemId, int quantity) => InventoryResult.InvalidItem;
#pragma warning disable 67
            public event Action InventoryChanged;
            public event Action EquipmentChanged;
#pragma warning restore 67
        }
    }
}
#endif

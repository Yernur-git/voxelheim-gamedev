#if UNITY_EDITOR
using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using Voxelheim.Combat;
using Voxelheim.Core;
using Voxelheim.World;

namespace Voxelheim.Game.PlayModeTests
{
    /// <summary>
    /// Defense video 4 (only with VOXELHEIM_GAME_VIDEO): combat at the forest edge on PC input (keys 1 / 2, the pad stick,
    /// jump / roll buttons). The orc: sword combo, jump with landing and roll, the axe's heavy hits, a fireball. Then a new
    /// elf: the magic staff's bolts, fireballs and Heal. Weapons are added to the bag and equipped through the inventory
    /// API (the hero really holds them); damage numbers and hit reactions are the game's own.
    /// </summary>
    public partial class GameLoopPlayTests
    {
        [UnityTest, Timeout(2400000)]
        public IEnumerator Video04_combat_and_animations()
        {
            var root = VideoRootOrIgnore();
            yield return VideoSession(root, "04_combat_and_animations", Orc, true, CombatVideo);
        }

        private IEnumerator CombatVideo()
        {
            Assert.IsTrue(_world.TryGetSpawnPose(WorldIds.SpawnForestEdge, out var edge));
            var zone = Zone(WorldIds.SpawnForestEdge);
            yield return Place(edge.position - edge.forward * 10f, edge.position);
            yield return FramesUntil(() => zone.ActiveCount >= 2, 600);

            StartRecording();
            Mark("Орк с мечом: комбо из трёх ударов, числа урона");
            yield return Frames(10);
            yield return Fight(30f, 2, FightInput.Keys, "04_sword_hit");
            yield return Frames(15);

            Mark("Прыжок с приземлением и перекат");
            yield return Moves(edge.position - edge.forward * 14f, "04_jump");

            Mark("Топор: тяжёлые удары");
            Assert.AreEqual(InventoryResult.Success, _inv.TryAdd(CombatIds.Axe, 1));
            Assert.AreEqual(InventoryResult.Success, _inv.TryEquipWeapon(CombatIds.Axe));
            Assert.IsTrue(_slots.TryAssign(0, CombatIds.Axe));
            yield return Frames(30);
            Assert.AreEqual(CombatIds.Axe, _inv.EquippedWeaponId);
            yield return FramesUntil(() => Nearest(30f) != null, 450);
            yield return Fight(30f, 2, FightInput.Keys, "04_axe_hit", true);
            yield return Frames(20);
            Mark("Огненный шар");
            // the fights above can use the orc's small mana pool on fireballs: a mana potion from the bag (key 4) refills it
            Assert.AreEqual(InventoryResult.Success, _inv.TryAdd(CombatIds.ManaPotion, 1));
            yield return FireballShowcase(edge.position, "04_fireball");

            // ---- the elf with the magic staff
            yield return OffCamera(RestartAs("race.elf")); // a cut: new game as the elf
            Assert.AreEqual(InventoryResult.Success, _inv.TryAdd(CombatIds.Staff, 1));
            Assert.AreEqual(InventoryResult.Success, _inv.TryEquipWeapon(CombatIds.Staff));
            Assert.IsTrue(_slots.TryAssign(0, CombatIds.Staff));
            Assert.IsTrue(_world.TryGetSpawnPose(WorldIds.SpawnForestEdge, out edge));
            zone = Zone(WorldIds.SpawnForestEdge);
            yield return OffCamera(Place(edge.position - edge.forward * 13f, edge.position));
            yield return OffCamera(FramesUntil(() => zone.ActiveCount >= 2, 600));
            Mark("Эльф с посохом: магические снаряды");
            yield return Frames(15);
            yield return Fight(35f, 2, FightInput.Keys, "04_staff_bolt");
            Mark("Огненный шар эльфа (+20 % к магии)");
            yield return FireballShowcase(edge.position, "04_elf_fireball");

            Mark("Лечение");
            Assert.IsTrue(_slots.TryAssign(1, CombatIds.Heal));
            yield return HealShowcase(edge.position);
            yield return Frames(30);
        }

        /// <summary>
        /// Fights with Heal in slot 2: <see cref="Fight"/> casts it (key 2) when the goblins bring the elf under 55 % HP;
        /// the still is taken as it lands. If the fight never gets that far, a goblin's blows are applied as damage in a
        /// quiet moment and Heal is cast by key 2.
        /// </summary>
        private IEnumerator HealShowcase(Vector3 around)
        {
            _castSpell = CombatIds.Heal;
            _castFrame = -1;
            _castStill = "04_heal";
            try
            {
                if (Nearest(30f) == null) yield return OffCamera(BackToGoblins(around));
                yield return Fight(20f, 99, FightInput.Keys, null, true, 30f,
                    () => (_castFrame >= 0 && Time.frameCount - _castFrame > 45) || (_castFrame < 0 && Nearest(30f) == null));
                Assert.IsTrue(_player.IsAlive, "the elf survives the fight");
                if (_castFrame < 0)
                {
                    var v = _player.Vitals;
                    if (v.Health > v.MaxHealth * 0.6f) _player.ApplyDamage(new DamageRequest(v.MaxHealth * 0.45f, DamageType.Physical, CombatTeam.Enemy, null));
                    yield return Frames(30);
                    var before = _player.Vitals.Health;
                    yield return FramesUntil(() => _slots.GetState(1).Ready && !_caster.IsCasting, 200);
                    yield return PressKey(Key.Digit2);
                    yield return Frames(4);
                    Still("04_heal");
                    yield return Frames(50);
                    Assert.Greater(_player.Vitals.Health, before, "Heal restored health");
                }
            }
            finally
            {
                _castSpell = CombatIds.Fireball;
                _castStill = null;
            }
        }

        /// <summary>Runs, jumps (the landing dust and squash), runs on, rolls; twice.</summary>
        private IEnumerator Moves(Vector3 runTo, string still)
        {
            for (var rep = 0; rep < 2; rep++)
            {
                var to = (rep == 0 ? runTo : runTo + Vector3.Cross(Vector3.up, runTo - _player.transform.position).normalized * 6f) - _player.transform.position;
                for (var i = 0; i < 14; i++)
                {
                    Steer(to, 1f, _player.transform.position + to);
                    yield return Frame();
                }

                Steer(to, 1f, _player.transform.position + to);
                _padState = _padState.WithButton(GamepadButton.South);
                yield return Frame();
                for (var i = 0; i < 30; i++)
                {
                    Steer(to, 1f, _player.transform.position + to);
                    yield return Frame();
                    if (rep == 0 && i == 7 && still != null) Still(still);
                }

                Steer(to, 1f, _player.transform.position + to);
                _padState = _padState.WithButton(GamepadButton.East);
                yield return Frame();
                for (var i = 0; i < 26; i++)
                {
                    Steer(to, 0.6f, _player.transform.position + to);
                    yield return Frame();
                }
            }

            yield return Frames(20);
        }

        /// <summary>
        /// Fights on (melee up close, as in <see cref="Fight"/>) until the slot-2 Fireball (key 2) is cast at a goblin
        /// 3.5-11 m away; the still is taken while it flies.
        /// </summary>
        private IEnumerator FireballShowcase(Vector3 around, string still)
        {
            if (_slots.GetState(1).Id != CombatIds.Fireball) Assert.IsTrue(_slots.TryAssign(1, CombatIds.Fireball));
            if (!_slots.GetState(1).EnoughMana && _inv.GetCount(CombatIds.ManaPotion) > 0)
            {
                yield return PressKey(Key.Digit4);
                yield return Frames(20);
            }

            Assert.IsTrue(_slots.GetState(1).EnoughMana, "mana for the fireball");
            if (Nearest(30f) == null) yield return OffCamera(BackToGoblins(around));
            _castFrame = -1;
            _castStill = still;
            // stop when the fireball has landed, or when no goblin is left nearby (no idle frames; the loop below goes back off camera)
            Func<bool> castSeen = () => (_castFrame >= 0 && Time.frameCount - _castFrame > 50) || (_castFrame < 0 && Nearest(30f) == null);
            yield return Fight(10f, 99, FightInput.Keys, null, false, 30f, castSeen);
            for (var attempt = 0; attempt < 3 && _castFrame < 0 && _player.IsAlive; attempt++)
            {
                // Goblins charge into melee range, so a melee hero rarely gets the 3.5-11 m window: a cut in the video,
                // the hero steps back to ~8 m from a goblin, facing it, and the fight (with its fireball rule) goes on.
                var enemy = Nearest(40f);
                if (enemy == null)
                {
                    yield return OffCamera(BackToGoblins(around));
                    continue;
                }

                var away = _player.transform.position - enemy.Position;
                away.y = 0f;
                if (away.sqrMagnitude < 0.01f) away = -enemy.transform.forward;
                yield return OffCamera(PlaceAndSettle(enemy.Position + away.normalized * 8f, enemy.Position));
                yield return Fight(6f, 99, FightInput.Keys, null, false, 30f, castSeen);
            }

            _castStill = null;
            Assert.IsTrue(_castFrame >= 0, "the fireball was cast on camera");
            Assert.IsTrue(_player.IsAlive, "the hero survives the showcase");
            yield return Fight(8f, 1, FightInput.Keys, null, true);
        }

        /// <summary>Off camera: back to 12 m from the spawn point and wait until a goblin (re)spawned within 30 m.</summary>
        private IEnumerator BackToGoblins(Vector3 around)
        {
            var away = _player.transform.position - around;
            away.y = 0f;
            if (away.sqrMagnitude < 1f) away = Vector3.back;
            yield return PlaceAndSettle(around + away.normalized * 12f, around);
            yield return FramesUntil(() => Nearest(30f) != null, 1800);
        }

        private IEnumerator PlaceAndSettle(Vector3 position, Vector3 lookAt)
        {
            yield return Place(position, lookAt);
            for (var i = 0; i < 20; i++)
            {
                Steer(Vector3.zero, 0f, lookAt); // the camera turns towards the goblin
                yield return Frame();
            }
        }
    }
}
#endif

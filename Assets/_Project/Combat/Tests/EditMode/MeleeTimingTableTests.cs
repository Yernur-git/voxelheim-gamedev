using NUnit.Framework;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Combat.Tests
{
    public class MeleeTimingTableTests
    {
        [Test]
        public void Listed_weapon_uses_its_own_window_others_fall_back_to_the_tuning()
        {
            var go = new GameObject("attacker");
            var table = ScriptableObject.CreateInstance<MeleeTimingTable>();
            try
            {
                var melee = go.AddComponent<MeleeAttacker>();
                var axe = new WeaponInfo(CombatIds.Axe, 28f, DamageType.Physical, 1.9f, 0.85f);
                var sword = new WeaponInfo(CombatIds.Sword, 20f, DamageType.Physical, 2f, 0.55f);

                melee.GetHitWindow(axe, out var s0, out var e0);
                Assert.AreEqual(melee.Tuning.HitWindowStart, s0, 1e-5f, "no table: tuning window");
                Assert.AreEqual(melee.Tuning.HitWindowEnd, e0, 1e-5f);

                table.SetEntries(new MeleeTimingTable.Entry { weaponId = CombatIds.Axe, hitWindowStart = 0.3f, hitWindowEnd = 0.2f });
                var field = typeof(MeleeAttacker).GetField("timing", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                field.SetValue(melee, table);

                melee.GetHitWindow(axe, out var s1, out var e1);
                Assert.AreEqual(0.3f, s1, 1e-5f, "axe: table window");
                Assert.AreEqual(0.3f, e1, 1e-5f, "end is never before the start");

                melee.GetHitWindow(sword, out var s2, out var e2);
                Assert.AreEqual(melee.Tuning.HitWindowStart, s2, 1e-5f, "sword is not listed: tuning window");
                Assert.AreEqual(melee.Tuning.HitWindowEnd, e2, 1e-5f);
                Assert.IsFalse(table.TryGet(null, out _, out _));
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(table);
            }
        }
    }
}

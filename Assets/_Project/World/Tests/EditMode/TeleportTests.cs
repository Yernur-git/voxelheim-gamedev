using NUnit.Framework;
using UnityEngine;
using Voxelheim.Core;
using Voxelheim.World.Testing;

namespace Voxelheim.World.Tests
{
    /// <summary>IPlayerCharacter.Teleport on the World stub (the real one belongs to Player &amp; Combat).</summary>
    public class TeleportTests
    {
        private TestContent _c;

        [SetUp] public void SetUp() => _c = new TestContent();
        [TearDown] public void TearDown() => _c.Dispose();

        [Test]
        public void Teleport_moves_the_player_and_keeps_hp_and_mp()
        {
            var stub = _c.Add<StubPlayerCharacter>("Player");
            stub.DebugSetVitals(40f, 25f);
            var vitalsEvents = 0;
            stub.VitalsChanged += _ => vitalsEvents++;

            IPlayerCharacter player = stub;
            var rotation = Quaternion.Euler(0f, 90f, 0f);
            player.Teleport(new Vector3(200f, 1f, 5f), rotation);

            Assert.Less(Vector3.Distance(new Vector3(200f, 1f, 5f), player.Root.position), 0.001f);
            Assert.Less(Quaternion.Angle(rotation, player.Root.rotation), 0.01f);
            Assert.AreEqual(40f, player.Vitals.Health);
            Assert.AreEqual(25f, player.Vitals.Mana);
            Assert.AreEqual(100f, player.Vitals.MaxHealth);
            Assert.AreEqual(0, vitalsEvents, "Teleport raises no VitalsChanged");
            Assert.AreEqual(1, stub.TeleportCount);
        }

        [Test]
        public void Teleport_is_ignored_while_dead_and_only_respawn_revives()
        {
            var stub = _c.Add<StubPlayerCharacter>("Player");
            IPlayerCharacter player = stub;
            var died = 0;
            player.Died += () => died++;
            stub.transform.position = new Vector3(1f, 0f, 1f);
            stub.Die();
            Assert.AreEqual(1, died);

            player.Teleport(new Vector3(50f, 0f, 50f), Quaternion.identity);
            Assert.AreEqual(new Vector3(1f, 0f, 1f), player.Root.position);
            Assert.AreEqual(0, stub.TeleportCount);
            Assert.IsFalse(player.Vitals.IsAlive);

            player.Respawn(new Vector3(30f, 0f, 6f), Quaternion.identity);
            Assert.IsTrue(player.Vitals.IsAlive);
            Assert.AreEqual(100f, player.Vitals.Health, "Respawn (death coordinator only) refills");
            player.Teleport(new Vector3(31f, 0f, 6f), Quaternion.identity);
            Assert.AreEqual(1, stub.TeleportCount);
        }
    }
}

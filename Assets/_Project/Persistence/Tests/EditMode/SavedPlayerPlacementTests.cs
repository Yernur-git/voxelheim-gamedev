using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using Voxelheim.Core;
using Object = UnityEngine.Object;

namespace Voxelheim.Persistence.Tests
{
    /// <summary>
    /// A5: a position inside a transient dungeon floor (or of a dead player) is never saved; after a load without a
    /// usable position, and after a new game, the player is teleported to IWorldProgress.TryGetRespawnPoint.
    /// </summary>
    public class SavedPlayerPlacementTests
    {
        private string _dir;
        private FakePlayer _player;
        private FakeWorld _world;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "voxelheim-placement-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _player = new FakePlayer();
            _world = new FakeWorld { RespawnPosition = new Vector3(10f, 1f, 20f) };
        }

        [TearDown]
        public void TearDown()
        {
            _player.Dispose();
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        private SaveCoordinator NewCoordinator()
        {
            return new SaveCoordinator(new PhysicalFileSystem(), _dir, new ISaveParticipant[] { new PlayerSection(_player) })
            {
                BeforeWrite = data => SavedPlayerPlacement.BeforeWrite(data, _world, _player),
                AfterRead = data => SavedPlayerPlacement.AfterRead(data, _world, _player),
                AfterReset = () => SavedPlayerPlacement.PlaceAtRespawnPoint(_world, _player),
            };
        }

        [Test]
        public void Overworld_position_is_saved_and_restored_as_is()
        {
            var coordinator = NewCoordinator();
            _player.Root.position = new Vector3(3f, 0f, 4f);
            Assert.IsTrue(coordinator.Save());

            _player.Root.position = Vector3.zero;
            Assert.AreEqual(SaveLoadOutcome.Loaded, coordinator.Load().Outcome);
            Assert.AreEqual(new Vector3(3f, 0f, 4f), _player.Root.position);
            Assert.AreEqual(0, _world.RespawnQueries, "a usable position needs no respawn point");
        }

        [Test]
        public void Saving_inside_a_floor_drops_the_position_and_load_uses_the_respawn_point()
        {
            var coordinator = NewCoordinator();
            _world.CurrentFloorId = "floor.ruins_1";
            _player.Root.position = new Vector3(203f, 0f, 5f); // floor content offset x = 200
            Assert.IsTrue(coordinator.Save());
            StringAssert.Contains("\"hasPosition\": false", File.ReadAllText(coordinator.SavePath));

            _world.CurrentFloorId = null; // World left the floor on load (its ReadFrom)
            _player.Root.position = new Vector3(-1f, 0f, -1f);
            Assert.AreEqual(SaveLoadOutcome.Loaded, coordinator.Load().Outcome);
            Assert.AreEqual(new Vector3(10f, 1f, 20f), _player.Root.position, "teleported to the village/checkpoint");
            Assert.AreEqual(1, _player.Teleports);
        }

        [Test]
        public void A_dead_player_is_saved_without_a_position_and_placed_at_the_respawn_point()
        {
            var data = new SaveData();
            data.player.hasPosition = true;
            _player.Health = 0f;
            Assert.IsTrue(SavedPlayerPlacement.BeforeWrite(data, _world, _player));
            Assert.IsFalse(data.player.hasPosition);

            // An older file with HP 0 and a position: the position is not used either.
            data.player.hasPosition = true;
            data.player.health = 0f;
            Assert.IsTrue(SavedPlayerPlacement.NeedsRespawnPoint(data));
            Assert.IsFalse(SavedPlayerPlacement.AfterRead(data, _world, _player), "Teleport never revives: a dead player is the death coordinator's");
            _player.Health = 100f; // revived by its own ReadFrom (PlayerVitals restores HP 0 as full)
            Assert.IsTrue(SavedPlayerPlacement.AfterRead(data, _world, _player));
            Assert.AreEqual(new Vector3(10f, 1f, 20f), _player.Root.position);
        }

        [Test]
        public void New_game_places_the_player_at_the_respawn_point()
        {
            _player.Root.position = new Vector3(203f, 0f, 5f);
            NewCoordinator().ResetForNewGame();
            Assert.AreEqual(new Vector3(10f, 1f, 20f), _player.Root.position);
        }

        [Test]
        public void Without_world_or_player_nothing_changes()
        {
            var data = new SaveData();
            data.player.hasPosition = true;
            data.player.health = 50f;
            Assert.IsFalse(SavedPlayerPlacement.BeforeWrite(data, null, null));
            Assert.IsTrue(data.player.hasPosition);
            Assert.IsFalse(SavedPlayerPlacement.AfterRead(data, null, _player));
            Assert.IsFalse(SavedPlayerPlacement.PlaceAtRespawnPoint(_world, null));
        }

        // ---- fakes ----------------------------------------------------------------------------

        /// <summary>Writes the player section like PlayerVitals does (always a position).</summary>
        private sealed class PlayerSection : ISaveParticipant
        {
            private readonly FakePlayer _player;
            public PlayerSection(FakePlayer player) => _player = player;
            public SaveLoadPhase Phase => SaveLoadPhase.PlayerState;
            public void ResetForNewGame() { }

            public void WriteTo(SaveData data)
            {
                data.player.health = _player.Health;
                data.player.hasPosition = true;
                data.player.position = _player.Root.position;
            }

            public void ReadFrom(SaveData data)
            {
                if (data.player.hasPosition) _player.Root.position = data.player.position;
            }
        }

        private sealed class FakePlayer : IPlayerCharacter, IDisposable
        {
            private readonly GameObject _go = new GameObject("FakePlayer");
            public float Health = 100f;
            public int Teleports;
            public Transform Root => _go.transform;
            public VitalsSnapshot Vitals => new VitalsSnapshot(Health, 100f, 50f, 50f);
            public event Action<VitalsSnapshot> VitalsChanged { add { } remove { } }
            public event Action Died { add { } remove { } }
            public void Respawn(Vector3 position, Quaternion rotation) => throw new InvalidOperationException("only the death coordinator respawns");

            public void Teleport(Vector3 position, Quaternion rotation)
            {
                if (Health <= 0f) return;
                Teleports++;
                _go.transform.SetPositionAndRotation(position, rotation);
            }

            public void Dispose() => Object.DestroyImmediate(_go);
        }

        private sealed class FakeWorld : IWorldProgress
        {
            public Vector3 RespawnPosition;
            public int RespawnQueries;
            public string CurrentFloorId { get; set; }
            public string FactionId => null;
            public ObjectiveInfo CurrentObjective => default;
            public bool IsGameCompleted => false;
            public event Action<string> FactionChanged { add { } remove { } }
            public event Action<ObjectiveInfo> ObjectiveChanged { add { } remove { } }
            public event Action<string> QuestCompleted { add { } remove { } }
            public event Action<string> FloorCleared { add { } remove { } }
            public event Action GameCompleted { add { } remove { } }
            public event Action<ItemStack> ResourceCollected { add { } remove { } }

            public bool TryGetRespawnPoint(out Vector3 position, out Quaternion rotation)
            {
                RespawnQueries++;
                position = RespawnPosition;
                rotation = Quaternion.identity;
                return true;
            }
        }
    }
}

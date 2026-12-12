using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Voxelheim.Core;
using Object = UnityEngine.Object;

namespace Voxelheim.Audio.Tests
{
    /// <summary>MusicDirector and SoundCuePlayer driven by hand (Tick / OnPlayed) with generated clips.</summary>
    public class MusicDirectorTests
    {
        private readonly List<Object> _created = new List<Object>();
        private MusicLibrary _library;
        private MusicDirector _director;
        private FakeWorld _world;
        private FakeHero _hero;

        private AudioClip Clip(string name, float seconds)
        {
            var clip = AudioClip.Create(name, Mathf.CeilToInt(seconds * 8000), 1, 8000, false);
            _created.Add(clip);
            return clip;
        }

        [SetUp]
        public void SetUp()
        {
            SoundCues.ResetForTests();
            _library = ScriptableObject.CreateInstance<MusicLibrary>();
            _created.Add(_library);
            var music = new List<MusicLibrary.Entry>();
            foreach (var mood in new[] { MusicMoods.Menu, MusicMoods.Village, MusicMoods.Overworld, MusicMoods.Dungeon, MusicMoods.Boss })
                music.Add(new MusicLibrary.Entry { key = mood, clip = Clip(mood, 4f), volume = 0.8f, loop = true });
            music.Add(new MusicLibrary.Entry { key = MusicMoods.Victory, clip = Clip("victory", 1f), volume = 0.8f, loop = false });
            var amb = new List<MusicLibrary.Entry>();
            foreach (var key in new[] { AmbienceKeys.Menu, AmbienceKeys.Village, AmbienceKeys.Overworld, AmbienceKeys.Dungeon })
                amb.Add(new MusicLibrary.Entry { key = key, clip = Clip(key, 4f), volume = 0.8f, loop = true });
            _library.Set(music, amb);

            var go = new GameObject("Director");
            _created.Add(go);
            _hero = new FakeHero();
            _created.Add(_hero.Go);
            _world = new FakeWorld();
            _director = go.AddComponent<MusicDirector>();
            _director.Configure(_library, null, _hero, _world, 2f, 0f);
        }

        [TearDown]
        public void TearDown()
        {
            SoundCues.ResetForTests();
            if (_director != null) _director.Detach();
            foreach (var o in _created) Object.DestroyImmediate(o);
            _created.Clear();
        }

        private void Run(float seconds)
        {
            for (var t = 0f; t < seconds; t += 0.05f) _director.Tick(0.05f);
        }

        [Test]
        public void StartsWithOverworld_OutsideTheVillage()
        {
            _hero.Go.transform.position = new Vector3(5f, 0f, 50f);
            Run(0.3f);
            Assert.AreEqual(MusicMoods.Overworld, _director.CurrentMood);
            Assert.AreEqual(AmbienceKeys.Overworld, _director.CurrentAmbience);
        }

        [Test]
        public void VillageArea_SwitchesToVillageMusic_AndTheCrossfadeCompletes()
        {
            _hero.Go.transform.position = new Vector3(5f, 0f, 50f);
            Run(2.5f);
            _hero.Go.transform.position = new Vector3(30f, 0f, 20f);
            Run(0.3f);
            Assert.AreEqual(MusicMoods.Village, _director.CurrentMood);
            var mixer = _director.MusicMixer;
            Assert.Less(mixer.LevelOf(mixer.Find(MusicMoods.Village)), 1f, "fading in");
            Run(2.5f);
            Assert.AreEqual(MusicMoods.Village, mixer.ActiveKey);
            Assert.AreEqual(1f, mixer.LevelOf(mixer.Find(MusicMoods.Village)), 1e-4f);
            Assert.AreEqual(-1, mixer.Find(MusicMoods.Overworld), "old music released after the fade");
        }

        [Test]
        public void ExplicitMenuMood_Wins_ThenClearsBackToAutomatic()
        {
            SoundCues.SetMood(MusicMoods.Menu);
            Run(0.3f);
            Assert.AreEqual(MusicMoods.Menu, _director.CurrentMood);
            Assert.AreEqual(AmbienceKeys.Menu, _director.CurrentAmbience);
            SoundCues.SetMood(null);
            _world.FloorId = "floor.1";
            Run(0.3f);
            Assert.AreEqual(MusicMoods.Dungeon, _director.CurrentMood);
            Assert.AreEqual(AmbienceKeys.Dungeon, _director.CurrentAmbience);
            Assert.IsTrue(_director.IsUnderground);
        }

        [Test]
        public void GameCompleted_PlaysTheFanfareOnce_ThenReturns()
        {
            _hero.Go.transform.position = new Vector3(5f, 0f, 50f);
            Run(2.5f);
            _world.Complete();
            Run(0.3f);
            Assert.AreEqual(MusicMoods.Victory, _director.CurrentMood);
            Run(3f); // the 1 s test fanfare has ended (EditMode sources do not play: the director's own clock ends it)
            Assert.AreEqual(MusicMoods.Overworld, _director.CurrentMood);
        }
    }

    /// <summary>World stand-in: current floor and the game-completed event.</summary>
    public sealed class FakeWorld : IWorldProgress
    {
        public string FloorId;
        public string FactionId => null;
        public ObjectiveInfo CurrentObjective => default;
        public string CurrentFloorId => FloorId;
        public bool IsGameCompleted { get; private set; }
        public event Action<string> FactionChanged { add { } remove { } }
        public event Action<ObjectiveInfo> ObjectiveChanged { add { } remove { } }
        public event Action<string> QuestCompleted { add { } remove { } }
        public event Action<string> FloorCleared { add { } remove { } }
        public event Action GameCompleted;
        public event Action<ItemStack> ResourceCollected { add { } remove { } }

        public void Complete()
        {
            IsGameCompleted = true;
            GameCompleted?.Invoke();
        }

        public bool TryGetRespawnPoint(out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            return false;
        }
    }

    /// <summary>Hero stand-in with a transform.</summary>
    public sealed class FakeHero : IPlayerCharacter
    {
        public readonly GameObject Go = new GameObject("Hero");
        public Transform Root => Go.transform;
        public VitalsSnapshot Vitals => new VitalsSnapshot(1, 1, 1, 1);
        public event Action<VitalsSnapshot> VitalsChanged { add { } remove { } }
        public event Action Died { add { } remove { } }
        public void Respawn(Vector3 position, Quaternion rotation) { }
        public void Teleport(Vector3 position, Quaternion rotation) { }
    }
}

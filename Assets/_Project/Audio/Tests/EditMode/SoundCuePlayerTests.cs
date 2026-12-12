using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Voxelheim.Audio.EditorTools;
using Voxelheim.Core;

namespace Voxelheim.Audio.Tests
{
    /// <summary>SoundCuePlayer with the built SoundCueLibrary: every cue plays, limits hold.</summary>
    public class SoundCuePlayerTests
    {
        private GameObject _go;
        private SoundCuePlayer _player;

        [SetUp]
        public void SetUp()
        {
            var library = AssetDatabase.LoadAssetAtPath<SoundCueLibrary>(AudioContentBuilder.CueLibraryPath);
            Assert.IsNotNull(library);
            _go = new GameObject("Cues");
            _player = _go.AddComponent<SoundCuePlayer>();
            _player.Configure(library);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_go);

        [Test]
        public void EveryCueId_IsMapped_AndPlays()
        {
            var ids = AudioContentBuilder.AllCueIds().Where(id => id != SoundCueIds.CampfireLoop).ToList();
            foreach (var id in ids)
            {
                Assert.IsTrue(_player.HasCue(id), id);
                var before = _player.PlayedCount;
                _player.OnPlayed(id, new Vector3(1f, 0f, 2f), true);
                Assert.AreEqual(before + 1, _player.PlayedCount, id);
                for (var v = 0; v < _player.Pool.VoiceCount; v++) _player.Pool.Free(v); // as if each sound had ended
            }

            Assert.AreEqual(0, _player.RejectedCount);
        }

        [Test]
        public void CampfireLoop_StartsOnce()
        {
            _player.OnPlayed(SoundCueIds.CampfireLoop, Vector3.zero, true);
            _player.OnPlayed(SoundCueIds.CampfireLoop, Vector3.zero, true);
            Assert.IsTrue(_player.IsLoopPlaying(SoundCueIds.CampfireLoop));
            _player.StopLoop(SoundCueIds.CampfireLoop);
        }

        [Test]
        public void RapidRepeats_AreLimitedByCooldown()
        {
            for (var i = 0; i < 6; i++) _player.OnPlayed(SoundCueIds.Footstep, Vector3.zero, true);
            Assert.AreEqual(1, _player.PlayedCount, "footstep cooldown");
            Assert.AreEqual(5, _player.RejectedCount);
        }

        [Test]
        public void UnknownCue_IsIgnored_WithOneWarning()
        {
            LogAssert.Expect(LogType.Warning, "SoundCuePlayer: no clips for cue 'sfx.unknown'.");
            _player.OnPlayed("sfx.unknown", Vector3.zero, false);
            _player.OnPlayed("sfx.unknown", Vector3.zero, false);
            Assert.AreEqual(0, _player.PlayedCount);
        }
    }
}

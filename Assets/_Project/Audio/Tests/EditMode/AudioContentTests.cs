using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Voxelheim.Audio.EditorTools;
using Voxelheim.Core;

namespace Voxelheim.Audio.Tests
{
    /// <summary>The built audio data (AudioContentBuilder) and the Android import settings.</summary>
    public class AudioContentTests
    {
        private static SoundCueLibrary Cues => AssetDatabase.LoadAssetAtPath<SoundCueLibrary>(AudioContentBuilder.CueLibraryPath);
        private static MusicLibrary Music => AssetDatabase.LoadAssetAtPath<MusicLibrary>(AudioContentBuilder.MusicLibraryPath);

        [Test]
        public void EverySoundCueId_HasClips()
        {
            Assert.IsNotNull(Cues, AudioContentBuilder.CueLibraryPath);
            var ids = AudioContentBuilder.AllCueIds().ToList();
            Assert.GreaterOrEqual(ids.Count, 26);
            CollectionAssert.IsEmpty(AudioContentBuilder.MissingCueIds(Cues).ToList());
            foreach (var cue in Cues.Cues) Assert.IsTrue(cue.dungeonClips.All(c => c != null), cue.id);
        }

        [Test]
        public void Footsteps_HaveVariations_ForGrassAndStone()
        {
            var steps = Cues.Find(SoundCueIds.Footstep);
            Assert.GreaterOrEqual(steps.clips.Length, 3);
            Assert.GreaterOrEqual(steps.dungeonClips.Length, 3);
            Assert.Greater(steps.cooldown, 0f);
        }

        [Test]
        public void CampfireLoop_LoopsOnlyInTheMenuMood()
        {
            var fire = Cues.Find(SoundCueIds.CampfireLoop);
            Assert.IsTrue(fire.loop);
            Assert.AreEqual(MusicMoods.Menu, fire.stopWhenMoodNot);
        }

        [Test]
        public void EveryMood_AndEveryAmbience_HasAClip()
        {
            Assert.IsNotNull(Music, AudioContentBuilder.MusicLibraryPath);
            foreach (var mood in AudioContentBuilder.AllMoods())
            {
                var e = Music.FindMusic(mood);
                Assert.IsNotNull(e, mood);
                Assert.IsNotNull(e.clip, mood);
                Assert.AreEqual(mood != MusicMoods.Victory, e.loop, mood + " loop flag");
            }

            foreach (var key in new[] { AmbienceKeys.Menu, AmbienceKeys.Village, AmbienceKeys.Overworld, AmbienceKeys.Dungeon })
            {
                Assert.IsNotNull(Music.FindAmbience(key)?.clip, key);
            }
        }

        [Test]
        public void MusicLoops_AreLongEnough_AndFanfareIsShort()
        {
            foreach (var e in Music.Music)
            {
                if (e.key == MusicMoods.Victory) Assert.That(e.clip.length, Is.InRange(6f, 12f), e.key);
                else Assert.That(e.clip.length, Is.InRange(60f, 90f), e.key);
            }
        }

        [Test]
        public void ImportSettings_AreAndroidFriendly()
        {
            foreach (var e in Music.Music.Concat(Music.Ambience))
            {
                var path = AssetDatabase.GetAssetPath(e.clip);
                if (!path.StartsWith(AudioImportRules.Root)) continue;
                var imp = (AudioImporter)AssetImporter.GetAtPath(path);
                Assert.AreEqual(AudioCompressionFormat.Vorbis, imp.defaultSampleSettings.compressionFormat, path);
                Assert.IsTrue(imp.loadInBackground, path);
                if (path.StartsWith(AudioImportRules.MusicFolder) && e.key != MusicMoods.Victory)
                    Assert.AreEqual(AudioClipLoadType.Streaming, imp.defaultSampleSettings.loadType, path);
            }

            foreach (var cue in Cues.Cues.Where(c => !c.loop))
            {
                foreach (var clip in cue.clips.Concat(cue.dungeonClips))
                {
                    var path = AssetDatabase.GetAssetPath(clip);
                    if (!path.StartsWith(AudioImportRules.SfxFolder)) continue; // Art Direction clips keep their settings
                    var imp = (AudioImporter)AssetImporter.GetAtPath(path);
                    Assert.IsTrue(imp.forceToMono, path);
                    Assert.AreNotEqual(AudioClipLoadType.Streaming, imp.defaultSampleSettings.loadType, path);
                }
            }
        }
    }
}

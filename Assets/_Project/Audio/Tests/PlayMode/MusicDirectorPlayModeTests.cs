using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Voxelheim.Core;

namespace Voxelheim.Audio.PlayModeTests
{
    /// <summary>The director in real frames: the requested mood fades in over the crossfade time and the old one stops.</summary>
    public class MusicDirectorPlayModeTests
    {
        private readonly List<Object> _created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            SoundCues.ResetForTests();
            foreach (var o in _created)
            {
                if (o != null) Object.Destroy(o);
            }

            _created.Clear();
        }

        private AudioClip Tone(string name, float seconds, float hz)
        {
            const int rate = 22050;
            var n = Mathf.CeilToInt(seconds * rate);
            var data = new float[n];
            for (var i = 0; i < n; i++) data[i] = 0.2f * Mathf.Sin(2f * Mathf.PI * hz * i / rate);
            var clip = AudioClip.Create(name, n, 1, rate, false);
            clip.SetData(data, 0);
            _created.Add(clip);
            return clip;
        }

        [UnityTest]
        public IEnumerator RequestedMood_CrossfadesIn_AndTheOldMusicStops()
        {
            var library = ScriptableObject.CreateInstance<MusicLibrary>();
            _created.Add(library);
            library.Set(new[]
            {
                new MusicLibrary.Entry { key = MusicMoods.Overworld, clip = Tone("ow", 5f, 220f), volume = 0.5f, loop = true },
                new MusicLibrary.Entry { key = MusicMoods.Menu, clip = Tone("menu", 5f, 330f), volume = 0.5f, loop = true },
            }, new MusicLibrary.Entry[0]);

            var go = new GameObject("Director");
            _created.Add(go);
            var director = go.AddComponent<MusicDirector>();
            director.Configure(library, null, null, null, 1.5f, 0f);

            var t = 0f;
            while (director.CurrentMood != MusicMoods.Overworld && t < 2f)
            {
                t += Time.unscaledDeltaTime;
                yield return null;
            }

            Assert.AreEqual(MusicMoods.Overworld, director.CurrentMood);
            yield return new WaitForSecondsRealtime(1.8f);

            SoundCues.SetMood(MusicMoods.Menu);
            yield return new WaitForSecondsRealtime(0.5f);
            Assert.AreEqual(MusicMoods.Menu, director.CurrentMood);
            var mixer = director.MusicMixer;
            var menuVoice = mixer.Find(MusicMoods.Menu);
            Assert.GreaterOrEqual(menuVoice, 0);
            Assert.Less(mixer.LevelOf(menuVoice), 1f, "still fading in");
            Assert.GreaterOrEqual(mixer.Find(MusicMoods.Overworld), 0, "old music still fading out");

            yield return new WaitForSecondsRealtime(1.8f);
            Assert.AreEqual(1f, mixer.LevelOf(menuVoice), 1e-4f, "crossfade completed");
            Assert.AreEqual(-1, mixer.Find(MusicMoods.Overworld), "old music released");
            var sources = go.GetComponentsInChildren<AudioSource>();
            var playing = 0;
            foreach (var s in sources)
            {
                if (s.isPlaying) playing++;
            }

            Assert.AreEqual(1, playing, "exactly one music source plays after the crossfade");
            director.Detach();
        }
    }
}

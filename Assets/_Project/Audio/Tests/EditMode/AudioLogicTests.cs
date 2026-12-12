using NUnit.Framework;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Audio.Tests
{
    public class MoodSelectorTests
    {
        private static MoodInputs In(string over = null, bool menu = false, bool dungeon = false, bool boss = false, bool village = false) =>
            new MoodInputs { Override = over, MenuStageActive = menu, InDungeon = dungeon, BossEngaged = boss, InVillage = village };

        [Test]
        public void DefaultIsOverworld_VillageInsideTheVillage_DungeonOnAFloor()
        {
            var s = new MoodSelector();
            Assert.AreEqual(MusicMoods.Overworld, s.Select(In(), 0f));
            Assert.AreEqual(MusicMoods.Village, s.Select(In(village: true), 1f));
            Assert.AreEqual(MusicMoods.Dungeon, s.Select(In(dungeon: true, village: true), 2f));
        }

        [Test]
        public void BossWinsOverDungeon_AndHoldsAFewSeconds()
        {
            var s = new MoodSelector { BossHoldSeconds = 5f };
            Assert.AreEqual(MusicMoods.Boss, s.Select(In(dungeon: true, boss: true), 10f));
            Assert.AreEqual(MusicMoods.Boss, s.Select(In(dungeon: true), 14f), "brief loss of the boss keeps the music");
            Assert.AreEqual(MusicMoods.Dungeon, s.Select(In(dungeon: true), 15.1f));
        }

        [Test]
        public void MenuStage_AndExplicitOverride_WinOverPlace()
        {
            var s = new MoodSelector();
            Assert.AreEqual(MusicMoods.Menu, s.Select(In(menu: true, village: true), 0f));
            Assert.AreEqual(MusicMoods.Menu, s.Select(In(over: MusicMoods.Menu, dungeon: true, boss: true), 1f));
            Assert.AreEqual(MusicMoods.Village, s.Select(In(over: MusicMoods.Village, dungeon: true), 2f));
            Assert.AreEqual(MusicMoods.Boss, s.Select(In(dungeon: true), 3f), "override cleared → automatic (boss hold from t=1)");
            Assert.AreEqual(MusicMoods.Dungeon, s.Select(In(dungeon: true), 7f), "hold over → dungeon");
        }

        [Test]
        public void Victory_PlaysOnce_ThenFallsBack_EvenIfOverrideStays()
        {
            var s = new MoodSelector();
            Assert.AreEqual(MusicMoods.Victory, s.Select(In(over: MusicMoods.Victory, village: true), 0f));
            Assert.AreEqual(MusicMoods.Victory, s.Select(In(over: MusicMoods.Victory, village: true), 5f));
            s.VictoryFinished();
            Assert.AreEqual(MusicMoods.Village, s.Select(In(over: MusicMoods.Victory, village: true), 10f));
            s.TriggerVictory();
            Assert.AreEqual(MusicMoods.Victory, s.Select(In(village: true), 11f), "GameCompleted triggers it without an override");
        }

        [Test]
        public void AmbienceFollowsThePlace()
        {
            Assert.AreEqual(AmbienceKeys.Menu, MoodSelector.AmbienceFor(MusicMoods.Menu, In(menu: true)));
            Assert.AreEqual(AmbienceKeys.Dungeon, MoodSelector.AmbienceFor(MusicMoods.Boss, In(dungeon: true)));
            Assert.AreEqual(AmbienceKeys.Overworld, MoodSelector.AmbienceFor(MusicMoods.Boss, In()));
            Assert.AreEqual(AmbienceKeys.Village, MoodSelector.AmbienceFor(MusicMoods.Village, In(village: true)));
            Assert.AreEqual(AmbienceKeys.Overworld, MoodSelector.AmbienceFor(MusicMoods.Overworld, In()));
        }

        [Test]
        public void VillageArea_HasHysteresis()
        {
            var a = new AreaHysteresis(new Rect(0, 0, 10, 10), 2f);
            Assert.IsFalse(a.Update(new Vector3(-1, 0, 5)));
            Assert.IsTrue(a.Update(new Vector3(1, 0, 5)));
            Assert.IsTrue(a.Update(new Vector3(-1.5f, 0, 5)), "inside the margin: still in the village");
            Assert.IsFalse(a.Update(new Vector3(-2.5f, 0, 5)));
            Assert.IsFalse(a.Update(new Vector3(-1f, 0, 5)), "re-enter only inside the area");
        }
    }

    public class CrossfadeMixerTests
    {
        [Test]
        public void Crossfade_IsEqualPower_AndCompletes()
        {
            var m = new CrossfadeMixer(3);
            var a = m.CrossfadeTo("a", 0f, out var assignedA);
            Assert.IsTrue(assignedA);
            m.Tick(0.01f);
            Assert.AreEqual(1f, m.LevelOf(a), 1e-5f);

            var b = m.CrossfadeTo("b", 2f, out var assignedB);
            Assert.IsTrue(assignedB);
            Assert.AreNotEqual(a, b);
            for (var i = 0; i < 10; i++) m.Tick(0.1f); // halfway
            var power = m.GainOf(a) * m.GainOf(a) + m.GainOf(b) * m.GainOf(b);
            Assert.AreEqual(1f, power, 0.02f, "equal-power: summed power stays constant");
            Assert.AreEqual(0.707f, m.GainOf(b), 0.01f);

            var released = 0;
            for (var i = 0; i < 11; i++) released |= m.Tick(0.1f);
            Assert.AreEqual(1f, m.LevelOf(b), 1e-5f);
            Assert.AreEqual("b", m.ActiveKey);
            Assert.IsNull(m.KeyOf(a), "the old voice is released when silent");
            Assert.AreNotEqual(0, released & (1 << a));
        }

        [Test]
        public void ReturningToAFadingMood_ReusesItsVoice()
        {
            var m = new CrossfadeMixer(2);
            var a = m.CrossfadeTo("a", 0f, out _);
            m.Tick(0.01f);
            m.CrossfadeTo("b", 2f, out _);
            m.Tick(0.5f);
            var again = m.CrossfadeTo("a", 2f, out var assigned);
            Assert.AreEqual(a, again);
            Assert.IsFalse(assigned, "no restart of a voice that is still playing");
            for (var i = 0; i < 30; i++) m.Tick(0.1f);
            Assert.AreEqual("a", m.ActiveKey);
        }

        [Test]
        public void NullFadesEverythingOut()
        {
            var m = new CrossfadeMixer(2);
            m.CrossfadeTo("a", 0f, out _);
            m.Tick(0.01f);
            m.CrossfadeTo(null, 1f, out _);
            for (var i = 0; i < 12; i++) m.Tick(0.1f);
            Assert.IsNull(m.ActiveKey);
        }
    }

    public class VoicePoolTests
    {
        [Test]
        public void VoiceLimit_ReusesTheOldestVoiceOfTheSameCue()
        {
            var p = new VoicePool(8, 2);
            var v1 = p.Acquire(0, 0.0f, 1f, 2, 0f);
            var v2 = p.Acquire(0, 0.1f, 1f, 2, 0f);
            var v3 = p.Acquire(0, 0.2f, 1f, 2, 0f);
            Assert.AreNotEqual(v1, v2);
            Assert.AreEqual(v1, v3, "third sound takes the oldest voice of the cue");
            Assert.AreEqual(2, p.ActiveVoices(0, 0.25f));
        }

        [Test]
        public void Cooldown_RejectsTooFastRepeats()
        {
            var p = new VoicePool(4, 1);
            Assert.GreaterOrEqual(p.Acquire(0, 1f, 0.5f, 3, 0.1f), 0);
            Assert.AreEqual(-1, p.Acquire(0, 1.05f, 0.5f, 3, 0.1f));
            Assert.GreaterOrEqual(p.Acquire(0, 1.11f, 0.5f, 3, 0.1f), 0);
        }

        [Test]
        public void FullPool_StealsLowestPriority_NeverAHigherOne()
        {
            var p = new VoicePool(2, 3);
            var low = p.Acquire(0, 0f, 5f, 4, 0f, 0);
            var high = p.Acquire(1, 0.1f, 5f, 4, 0f, 5);
            Assert.AreEqual(low, p.Acquire(2, 0.2f, 5f, 4, 0f, 1), "steals the low-priority voice");
            Assert.AreEqual(-1, p.Acquire(0, 0.3f, 5f, 4, 0f, 0), "cannot steal higher-priority voices");
            Assert.AreEqual(1, p.CueOf(high, 0.3f));
        }

        [Test]
        public void FinishedVoices_AreFreeAgain()
        {
            var p = new VoicePool(1, 2);
            var v = p.Acquire(0, 0f, 0.5f, 1, 0f, 9);
            Assert.AreEqual(v, p.Acquire(1, 0.6f, 0.5f, 1, 0f, 0));
        }
    }
}

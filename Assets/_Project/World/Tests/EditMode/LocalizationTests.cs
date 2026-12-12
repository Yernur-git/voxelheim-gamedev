using NUnit.Framework;
using Voxelheim.Core;
using Voxelheim.World.Testing;

namespace Voxelheim.World.Tests
{
    public class LocalizationTests
    {
        [Test]
        public void World_json_has_every_key_used_by_quests_npcs_and_floors_in_three_languages()
        {
            var en = WorldText.Load("en");
            var ru = WorldText.Load("ru");
            var kk = WorldText.Load("kk");
            Assert.Greater(en.Count, 30);
            var c = new TestContent();
            try
            {
                foreach (var q in c.Quests)
                {
                    Check(q.NameKey);
                    foreach (var step in q.Steps)
                    foreach (var o in step.Objectives) Check(o.TextKey);
                }
            }
            finally { c.Dispose(); }

            foreach (var key in new[]
                     {
                         "npc.elder.name", "npc.blacksmith.name", "floor.ruins_1.name", "floor.ruins_2.name", "floor.ruins_3.name",
                         "faction.iron_order.name", "faction.wildborn.name", "npc.elder.line.quest_start", "npc.elder.line.in_progress",
                         "npc.elder.line.choose_faction", "npc.elder.line.faction_chosen", "npc.elder.line.go_ruins", "npc.elder.line.victory",
                         "npc.blacksmith.line.greet", "ui.world.feedback.inventory_full",
                     }) Check(key);

            // Story content (Docs/STORY_AND_CONTENT.md): every NPC, every line TalkTo can return, every conversation line.
            foreach (var npc in new[] { WorldIds.Captain, WorldIds.Ranger, WorldIds.Scout })
            {
                Check(LocalizationKeys.NameOf(npc));
                Check(LocalizationKeys.DescriptionOf(npc));
            }

            foreach (var leader in new[] { WorldIds.Captain, WorldIds.Ranger })
            foreach (var line in new[] { "greet", "other_faction", "in_progress", "after", "victory" })
                Check(leader + ".line." + line);
            foreach (var key in new[]
                     {
                         "npc.elder.line.greet", "npc.elder.line.see_captain", "npc.elder.line.see_ranger", "npc.elder.line.see_scout",
                         "npc.scout.line.greet", "npc.scout.line.in_progress", WorldDialogues.PlayerSpeakerKey,
                         "ui.world.feedback.reward_kept", "ui.world.map.village", "spawn.east_quarry.name",
                         "quest.iron_oath.name", "quest.iron_oath.desc", "quest.iron_oath.obj.talk_captain", "quest.iron_oath.obj.gather_iron",
                         "quest.iron_oath.obj.gather_stone", "quest.iron_oath.obj.return_captain",
                         "quest.wild_hunt.name", "quest.wild_hunt.desc", "quest.wild_hunt.obj.talk_ranger", "quest.wild_hunt.obj.defeat_raiders",
                         "quest.wild_hunt.obj.gather_wood", "quest.wild_hunt.obj.return_ranger", "quest.main_ruins.obj.talk_scout",
                     }) Check(key);
            var dialogueLines = 0;
            foreach (var key in WorldDialogues.AllTextKeys())
            {
                Check(key);
                dialogueLines++;
            }

            Assert.GreaterOrEqual(dialogueLines, 25, "the multi-line conversations are listed");

            void Check(string key)
            {
                Assert.IsTrue(en.Has(key), "missing key " + key);
                Assert.AreNotEqual(key, en.Get(key));
                Assert.AreNotEqual(en.Get(key), ru.Get(key), "ru not translated: " + key);
                Assert.AreNotEqual(en.Get(key), kk.Get(key), "kk not translated: " + key);
            }

            // World owns faction.* (SHARED_CONTRACTS): every faction has a translated name and description.
            foreach (var faction in WorldIds.Factions)
            {
                Check(Core.LocalizationKeys.NameOf(faction));
                Check(Core.LocalizationKeys.DescriptionOf(faction));
            }

            Assert.AreEqual("Жабайы ұрпақ", kk.Get("faction.wildborn.name"));

            // Proper Kazakh letters, not Russian look-alikes.
            StringAssert.Contains("қ", kk.Get("npc.elder.name"));
            StringAssert.Contains("ң", kk.Get("npc.elder.line.choose_faction"));
            StringAssert.Contains("ә", kk.Get("npc.elder.line.quest_start"));
        }
    }

    /// <summary>A3: World's texts follow UI &amp; Services' language source; unwired = the language field (stage-2 behaviour).</summary>
    public class WorldLanguageSourceTests
    {
        private TestContent _c;

        [SetUp] public void SetUp() => _c = new TestContent();
        [TearDown] public void TearDown() => _c.Dispose();

        [Test]
        public void World_text_follows_the_language_source_to_kk_and_back()
        {
            var world = _c.NewWorldProgress();
            Assert.IsNull(world.LanguageSource);
            Assert.AreEqual("en", world.Language, "unwired: the language field");
            Assert.AreEqual("Elder", world.Text.Get("npc.elder.name"));

            var source = _c.Add<StubLanguageSource>("Language");
            var changes = 0;
            world.TextChanged += () => changes++;
            world.SetLanguageSource(source);
            Assert.AreSame(source, world.LanguageSource);
            Assert.AreEqual(1, changes, "wiring a source refreshes the labels once");

            Assert.IsTrue(source.SetLanguage(LanguageCodes.Kazakh));
            Assert.AreEqual(2, changes);
            Assert.AreEqual("kk", world.Language);
            Assert.AreEqual("Ақсақал", world.Text.Get("npc.elder.name"));

            Assert.IsTrue(source.SetLanguage(LanguageCodes.English));
            Assert.AreEqual(3, changes);
            Assert.AreEqual("Elder", world.Text.Get("npc.elder.name"));

            TestContent.Set(world, "language", "ru");
            world.SetLanguageSource(null);
            Assert.AreEqual(4, changes);
            Assert.AreEqual("ru", world.Language, "unwired again: back to the field");
            Assert.AreEqual("Старейшина", world.Text.Get("npc.elder.name"));
            source.SetLanguage(LanguageCodes.Kazakh);
            Assert.AreEqual(4, changes, "an unwired source no longer drives World");
            Assert.AreEqual("ru", world.Language);
        }
    }
}

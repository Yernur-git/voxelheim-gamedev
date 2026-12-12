using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Voxelheim.Core;

namespace Voxelheim.World.Tests
{
    /// <summary>WorldProgress as IFactionChoice (W3).</summary>
    public class FactionChoiceTests
    {
        private TestContent _c;

        [SetUp] public void SetUp() => _c = new TestContent();
        [TearDown] public void TearDown() => _c.Dispose();

        [Test]
        public void Factions_are_built_from_their_ids_with_the_standard_keys()
        {
            var world = _c.NewWorldProgress();
            IFactionChoice choice = world;
            CollectionAssert.AreEqual(new[] { WorldIds.IronOrder, WorldIds.Wildborn }, choice.Factions.Select(f => f.FactionId));
            foreach (var f in choice.Factions)
            {
                Assert.AreEqual(FactionInfo.FromId(f.FactionId).NameKey, f.NameKey);
                Assert.AreEqual(f.FactionId + ".name", f.NameKey);
                Assert.AreEqual(f.FactionId + ".desc", f.DescriptionKey);
                Assert.IsTrue(world.Text.Has(f.NameKey) && world.Text.Has(f.DescriptionKey), f.FactionId + " keys are in world.json");
            }
        }

        [Test]
        public void The_elder_requests_the_choice_when_the_quest_reaches_it_and_it_can_be_made_once()
        {
            var world = _c.NewWorldProgress();
            world.ResetForNewGame();
            IFactionChoice choice = world;
            var requests = 0;
            var changes = new List<string>();
            choice.FactionChoiceRequested += () => requests++;
            choice.FactionChanged += changes.Add;

            Assert.IsFalse(choice.IsAwaitingFactionChoice);
            Assert.IsFalse(choice.TryChooseFaction(WorldIds.IronOrder), "not awaiting yet");

            TestContent.PlayUntilFactionChoice(world.State); // the last elder talk reaches the choice step
            Assert.IsTrue(choice.IsAwaitingFactionChoice);
            Assert.AreEqual(1, requests, "raised once, by the talk that offers the choice");

            world.State.TalkTo(WorldIds.Blacksmith);
            Assert.AreEqual(1, requests, "other NPCs never offer it");
            world.State.TalkTo(WorldIds.Elder);
            Assert.AreEqual(2, requests, "talking to the elder again re-opens the dialogue (it may have been closed)");

            Assert.IsFalse(choice.TryChooseFaction("faction.pirates"), "unknown ID");
            Assert.IsFalse(choice.TryChooseFaction(null));
            Assert.IsTrue(choice.IsAwaitingFactionChoice, "a refused choice changes nothing");
            Assert.IsEmpty(changes);

            Assert.IsTrue(choice.TryChooseFaction(WorldIds.Wildborn));
            Assert.IsFalse(choice.TryChooseFaction(WorldIds.IronOrder), "already chosen");
            Assert.IsFalse(choice.TryChooseFaction(WorldIds.Wildborn), "already chosen");
            CollectionAssert.AreEqual(new[] { WorldIds.Wildborn }, changes, "FactionChanged once");
            Assert.AreEqual(WorldIds.Wildborn, choice.FactionId);
            Assert.IsFalse(choice.IsAwaitingFactionChoice);

            world.State.TalkTo(WorldIds.Elder);
            Assert.AreEqual(2, requests, "no request after the choice");
        }

        [Test]
        public void The_elder_npc_raises_the_request_and_the_choice_goes_only_through_IFactionChoice()
        {
            var world = _c.NewWorldProgress();
            world.ResetForNewGame();
            var elder = _c.Add<NpcInteractable>("NPC_Elder");
            TestContent.Set(elder, "world", world);
            TestContent.Set(elder, "npcId", WorldIds.Elder);
            TestContent.Set(elder, "offersFactionChoice", true);
            IFactionChoice choice = world;
            var requests = 0;
            var changes = new List<string>();
            choice.FactionChoiceRequested += () => requests++;
            choice.FactionChanged += changes.Add;

            Assert.IsFalse(choice.TryChooseFaction(WorldIds.IronOrder), "refused before the quest asks");
            elder.Interact(); // quest start
            for (var i = 0; i < 3; i++) world.State.ReportGathered(new ItemStack(WorldIds.Wood, 1));
            for (var i = 1; i <= 3; i++) world.State.ReportEnemyDefeated(new EnemyDefeatedInfo("spawn.forest_edge#" + i, WorldIds.GoblinRaider, UnityEngine.Vector3.zero, 0));
            Assert.AreEqual(0, requests);
            elder.Interact(); // return to the elder: he offers the choice
            Assert.AreEqual(1, requests);
            Assert.IsTrue(choice.IsAwaitingFactionChoice);

            Assert.IsTrue(choice.TryChooseFaction(WorldIds.IronOrder)); // what the UI dialogue calls
            Assert.IsFalse(choice.TryChooseFaction(WorldIds.Wildborn));
            Assert.AreEqual(WorldIds.IronOrder, world.FactionId);
            CollectionAssert.AreEqual(new[] { WorldIds.IronOrder }, changes);
        }

        [Test]
        public void The_temporary_faction_keys_are_gone()
        {
            Assert.IsNull(typeof(NpcInteractable).GetMethod("Choose"), "no key/NPC path to choose a faction");
            Assert.IsNull(typeof(InputActions).GetMethod("Previous"));
            Assert.IsNull(typeof(InputActions).GetMethod("Next"));
            var updateOverride = typeof(NpcInteractable).GetMethod("Update",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly);
            Assert.IsNull(updateOverride, "the elder no longer polls input");
            Assert.IsFalse(WorldText.Load("en").Has("ui.world.faction_choice"), "the [1]/[2] hint is removed");
        }

        [Test]
        public void Faction_and_pending_choice_survive_a_save()
        {
            var world = _c.NewWorldProgress();
            world.ResetForNewGame();
            TestContent.PlayUntilFactionChoice(world.State);
            var data = new SaveData();
            world.WriteTo(data);

            var copy = new WorldState(_c.Quests, WorldIds.MainQuest);
            copy.ReadFrom(data.world);
            Assert.IsTrue(copy.IsAwaitingFactionChoice, "a pending choice is still pending after loading");
            Assert.IsNull(copy.FactionId);

            world.TryChooseFaction(WorldIds.IronOrder);
            world.WriteTo(data);
            copy.ReadFrom(data.world);
            Assert.AreEqual(WorldIds.IronOrder, copy.FactionId);
            Assert.IsFalse(copy.IsAwaitingFactionChoice);
            Assert.IsFalse(copy.TryChooseFaction(WorldIds.Wildborn), "no second choice after loading");
        }
    }
}

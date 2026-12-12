using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Voxelheim.Core;
using Voxelheim.World.Testing;

namespace Voxelheim.World.Tests
{
    /// <summary>IInteractable / IInteractionFocus (W4), the blacksmith's IVendorScreen (W5) and World label fonts (W6).</summary>
    public class InteractionTests
    {
        private const string NotoRegular = "Assets/_Project/Shared/Fonts/NotoSans/NotoSans-Regular.ttf";

        private TestContent _c;

        [SetUp] public void SetUp() => _c = new TestContent();
        [TearDown] public void TearDown() => _c.Dispose();

        // Real runtime interactables (a MonoBehaviour from this Editor-only test assembly cannot be attached).
        private ResourceNode MakeNode(WorldProgress world, string name, string itemId, Vector3 position)
        {
            var node = _c.Add<ResourceNode>(name);
            node.transform.position = position;
            TestContent.Set(node, "world", world);
            TestContent.Set(node, "itemId", itemId);
            TestContent.Set(node, "promptKey", itemId == WorldIds.Wood ? "ui.world.prompt.gather_wood" : "ui.world.prompt.gather_stone");
            return node; // 2 charges of 1 item
        }

        private WorldProgress NewWorld()
        {
            var world = _c.NewWorldProgress();
            world.ResetForNewGame();
            return world;
        }

        [Test]
        public void Interactable_implements_IInteractable()
        {
            var world = NewWorld();
            IInteractable i = MakeNode(world, "Wood", WorldIds.Wood, new Vector3(3f, 0f, 4f));
            Assert.AreEqual("ui.world.prompt.gather_wood", i.PromptKey);
            Assert.AreEqual(new Vector3(3f, 2.2f, 4f), i.PromptPosition, "transform.position + labelOffset");
            Assert.IsTrue(i.CanInteract);
            i.Interact();
            i.Interact();
            Assert.AreEqual(2, _c.Inventory.GetCount(WorldIds.Wood));

            Assert.IsFalse(i.CanInteract, "depleted");
            Assert.AreEqual("ui.world.feedback.regrowing", i.PromptKey);
            i.Interact();
            Assert.AreEqual(2, _c.Inventory.GetCount(WorldIds.Wood), "Interact does nothing while CanInteract is false");

            var disabled = MakeNode(world, "Disabled", WorldIds.Wood, Vector3.zero);
            disabled.enabled = false;
            Assert.IsFalse(((IInteractable)disabled).CanInteract, "disabled component");
        }

        [Test]
        public void Focus_is_the_nearest_usable_interactable_in_range_and_one_press_interacts_once()
        {
            var world = NewWorld();
            var a = MakeNode(world, "Wood", WorldIds.Wood, Vector3.zero);
            var b = MakeNode(world, "Stone", WorldIds.Stone, new Vector3(1.5f, 0f, 0f));
            var all = new List<Interactable> { a, b };
            var focus = _c.Add<InteractionFocus>("Focus");
            IInteractionFocus f = focus;
            var changes = new List<IInteractable>();
            f.CurrentChanged += changes.Add;

            Assert.IsNull(f.Current);
            focus.Refresh(new Vector3(1.2f, 0f, 0f), all);
            Assert.AreSame(b, f.Current, "both in range, the stone node is nearer");
            Assert.IsTrue(b.IsFocused);
            Assert.IsFalse(a.IsFocused);
            focus.Refresh(new Vector3(1.25f, 0f, 0f), all);
            Assert.AreEqual(1, changes.Count, "no event while the focus stays the same");
            Assert.AreEqual(0, _c.Inventory.GetCount(WorldIds.Stone), "Refresh alone never interacts");

            // One press: exactly one interaction, on the focused object only.
            Assert.IsTrue(focus.TryInteract());
            Assert.AreEqual(1, _c.Inventory.GetCount(WorldIds.Stone));
            Assert.AreEqual(0, _c.Inventory.GetCount(WorldIds.Wood));

            Assert.IsTrue(focus.TryInteract()); // second press: the stone node is now depleted
            focus.Refresh(new Vector3(1.2f, 0f, 0f), all);
            Assert.AreSame(a, f.Current, "an unusable object is skipped");
            Assert.IsFalse(b.IsFocused);
            Assert.IsTrue(a.IsFocused);

            focus.Refresh(new Vector3(20f, 0f, 0f), all);
            Assert.IsNull(f.Current, "nothing in range");
            Assert.IsFalse(focus.TryInteract());
            focus.Refresh(null, all);
            Assert.IsNull(f.Current, "no player");

            Assert.AreEqual(3, changes.Count);
            Assert.AreSame(b, changes[0]);
            Assert.AreSame(a, changes[1]);
            Assert.IsNull(changes[2]);
            Assert.AreEqual(2, _c.Inventory.GetCount(WorldIds.Stone));
            Assert.AreEqual(0, _c.Inventory.GetCount(WorldIds.Wood));
        }

        [Test]
        public void Blacksmith_opens_the_vendor_screen_with_its_npc_id()
        {
            var world = _c.NewWorldProgress();
            world.ResetForNewGame();
            var vendor = _c.Add<StubVendorScreen>("StubVendorScreen");
            var smith = _c.Add<NpcInteractable>("NPC_Blacksmith");
            TestContent.Set(smith, "world", world);
            TestContent.Set(smith, "npcId", WorldIds.Blacksmith);
            TestContent.Set(smith, "vendorScreen.target", vendor);
            var closed = new List<string>();
            IVendorScreen screen = vendor;
            screen.VendorClosed += closed.Add;

            smith.Interact();
            Assert.IsTrue(screen.IsVendorOpen);
            Assert.AreEqual(WorldIds.Blacksmith, vendor.OpenVendorId);
            CollectionAssert.AreEqual(new[] { "npc.blacksmith -> opened" }, vendor.CallLog);

            vendor.Close();
            Assert.IsFalse(screen.IsVendorOpen);
            CollectionAssert.AreEqual(new[] { WorldIds.Blacksmith }, closed);
        }

        [Test]
        public void Without_a_usable_vendor_screen_the_blacksmith_only_talks()
        {
            var world = _c.NewWorldProgress();
            world.ResetForNewGame();
            var smith = _c.Add<NpcInteractable>("NPC_Blacksmith");
            TestContent.Set(smith, "world", world);
            TestContent.Set(smith, "npcId", WorldIds.Blacksmith);
            Assert.DoesNotThrow(() => smith.Interact(), "no vendor screen wired");

            var vendor = _c.Add<StubVendorScreen>("StubVendorScreen");
            vendor.SimulateBusy = true;
            TestContent.Set(smith, "vendorScreen.target", vendor);
            smith.Interact();
            Assert.IsFalse(vendor.IsVendorOpen);
            CollectionAssert.AreEqual(new[] { "npc.blacksmith -> refused" }, vendor.CallLog);
            Assert.IsFalse(vendor.TryOpenVendor("not an id"));
        }

        [Test]
        public void World_labels_use_the_shared_noto_font_and_fall_back_to_legacy_runtime()
        {
            var font = AssetDatabase.LoadAssetAtPath<Font>(NotoRegular);
            Assert.IsNotNull(font, NotoRegular);
            var host = _c.Add<BoxCollider>("LabelHost").transform;

            var noto = WorldLabel.Create(host, Vector3.zero, "Жабайы ұрпақ", 36, Color.yellow, font);
            Assert.AreEqual(font.name, noto.FontName);
            var text = noto.GetComponentInChildren<UnityEngine.UI.Text>();
            Assert.AreEqual(36, text.fontSize, "same size");
            Assert.AreEqual(Color.yellow, text.color, "same colour");

            var fallback = WorldLabel.Create(host, Vector3.zero, "x", 36, Color.yellow);
            Assert.AreEqual(WorldLabel.FallbackFont.name, fallback.FontName);
        }
    }
}
